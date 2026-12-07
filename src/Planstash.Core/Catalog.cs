using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Planstash.Core;

/// <summary>The local plan catalog shared by every Planstash process on this machine.</summary>
public sealed class Catalog
{
    private const string SelectPlans = """
        SELECT p.id, p.title, p.repo_id, r.name, COALESCE(p.local_status, p.file_status, 'unknown'), p.file_status,
               p.source, p.rel_path, p.availability, p.revision, p.updated_at
        FROM plans p LEFT JOIN repos r ON r.id = p.repo_id
        """;

    private readonly Database _db;
    private readonly Scanner _scanner;

    public Catalog(string? databasePath = null)
    {
        _db = new Database(databasePath ?? DefaultDatabasePath());
        _scanner = new Scanner(_db);
    }

    public static string DefaultDatabasePath() =>
        Environment.GetEnvironmentVariable("PLANSTASH_DB") is { Length: > 0 } path
            ? path
            : System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
                "Planstash", "planstash.db");

    public ScanReport Scan(string root, CancellationToken cancellation = default) => _scanner.Scan(root, cancellation);

    /// <summary>
    /// Rescans roots whose last attempt is older than <paramref name="maxAge"/>, within a time budget.
    /// Returns true when some root could not be brought up to date.
    /// </summary>
    public bool Refresh(TimeSpan maxAge, TimeSpan budget)
    {
        List<(string Path, string? Attempt)> roots;
        using (var c = _db.Open())
            roots = c.Query("SELECT path, last_attempt_at FROM roots", r => (r.GetString(0), r.Text(1)));

        using var timeout = new CancellationTokenSource(budget);
        var stale = false;
        foreach (var (path, attempt) in roots)
        {
            if (attempt is not null
                && DateTime.UtcNow - DateTime.Parse(attempt, null, DateTimeStyles.RoundtripKind) < maxAge) continue;
            stale |= !_scanner.Scan(path, timeout.Token).Completed;
        }
        return stale;
    }

    public string? LastScanAt()
    {
        using var c = _db.Open();
        return c.Scalar<string>("SELECT MIN(last_success_at) FROM roots");
    }

    public IReadOnlyList<string> ScanErrors()
    {
        using var c = _db.Open();
        return c.Query("SELECT path || ': ' || last_error FROM roots WHERE last_error IS NOT NULL", r => r.GetString(0));
    }

    public IReadOnlyList<RepositoryInfo> ListRepositories(string? query = null)
    {
        using var c = _db.Open();
        RequireInitialized(c);
        return c.Query("SELECT id, name, rel_path, path FROM repos ORDER BY name, path",
                r => new RepositoryInfo(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3)))
            .Where(r => Matches(query, r.Name, r.RelativePath))
            .ToList();
    }

    public PlanPage ListPlans(
        long? repoId = null,
        IReadOnlyCollection<string>? statuses = null,
        string? query = null,
        int limit = 25,
        string? cursor = null,
        bool includeMissing = false)
    {
        if (limit is < 1 or > 100) throw Invalid("limit must be between 1 and 100.");
        foreach (var status in statuses ?? [])
            if (status != PlanStatus.Unknown && !PlanStatus.Settable.Contains(status))
                throw Invalid($"Unknown status '{status}'.");
        var after = cursor is null ? long.MaxValue : ParseId(cursor);

        using var c = _db.Open();
        RequireInitialized(c);
        var all = c.Query(SelectPlans + " ORDER BY p.id DESC", Map)
            .Where(p => (repoId is null || p.RepoId == repoId)
                && (statuses is not { Count: > 0 } || statuses.Contains(p.Status))
                && (includeMissing || p.Availability != Availability.Missing)
                && Matches(query, p.Title, p.Repo, p.Path))
            .ToList();
        var rest = all.Where(p => ParseId(p.Id) < after).ToList();
        var page = rest.Take(limit).ToList();
        return new(page, all.Count, rest.Count > page.Count ? page[^1].Id : null);
    }

    public PlanDetail GetPlan(string id)
    {
        var key = ParseId(id);
        using var c = _db.Open();
        var plan = Find(c, null, key);
        var stored = c.Scalar<string>("SELECT markdown FROM plans WHERE id = $id", null, ("$id", key));
        if (plan.Source == "file")
        {
            var repo = c.Scalar<string>("SELECT path FROM repos WHERE id = $id", null, ("$id", plan.RepoId))!;
            stored = SafePath.TryRead(repo, plan.Path!);
        }
        var history = c.Query("SELECT at, from_status, to_status, actor, note FROM events WHERE plan_id = $id ORDER BY id DESC LIMIT 20",
            r => new PlanEvent(r.GetString(0), r.Text(1), r.GetString(2), r.GetString(3), r.Text(4)), null, ("$id", key));
        return new(plan, stored, history, Accesses(c, key));
    }

    /// <summary>Notes that an agent read a plan. A busy catalog must not fail the read itself.</summary>
    public void RecordAccess(string id, string actor)
    {
        var key = ParseId(id);
        try
        {
            using var c = _db.Open();
            c.Execute("INSERT INTO accesses (plan_id, at, actor) SELECT id, $at, $a FROM plans WHERE id = $id", null,
                ("$at", Sql.Now()), ("$a", actor), ("$id", key));
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)
        {
        }
    }

    public IReadOnlyList<PlanAccess> ListAccesses(string id)
    {
        using var c = _db.Open();
        return Accesses(c, ParseId(id));
    }

    private static List<PlanAccess> Accesses(SqliteConnection c, long id) =>
        c.Query("SELECT at, actor FROM accesses WHERE plan_id = $id ORDER BY id DESC LIMIT 50",
            r => new PlanAccess(r.GetString(0), r.GetString(1)), null, ("$id", id));

    public PlanSummary SavePlan(string title, string markdown, long? repoId = null, string? requestId = null, string actor = "user")
    {
        if (string.IsNullOrWhiteSpace(title)) throw Invalid("title is required.");
        if (Encoding.UTF8.GetByteCount(markdown) > Scanner.MaxFileBytes) throw Invalid("markdown is larger than 2 MiB.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title.Length}:{title}{repoId}:{markdown}")));

        return Write((c, tx) =>
        {
            if (requestId is not null)
            {
                var previous = c.Query("SELECT id, request_hash FROM plans WHERE request_id = $r",
                    r => (Id: r.GetInt64(0), Hash: r.GetString(1)), tx, ("$r", requestId));
                if (previous.Count > 0)
                    return previous[0].Hash == hash
                        ? Find(c, tx, previous[0].Id)
                        : throw new PlanstashException("conflict", "request_id was already used with different content. Use a new request_id.");
            }
            if (repoId is not null && c.Scalar<long>("SELECT COUNT(*) FROM repos WHERE id = $id", tx, ("$id", repoId)) == 0)
                throw new PlanstashException("not_found", $"No repository with id {repoId}. Call list_repositories.");

            var key = c.Scalar<long>("""
                INSERT INTO plans (repo_id, source, title, markdown, local_status, updated_at, request_id, request_hash)
                VALUES ($repo, 'app', $title, $markdown, 'open', $now, $request, $hash) RETURNING id
                """, tx, ("$repo", repoId), ("$title", title.Trim()), ("$markdown", markdown), ("$now", Sql.Now()),
                ("$request", requestId), ("$hash", hash));
            c.AddEvent(tx, key, null, PlanStatus.Open, actor, null);
            c.Touch(tx);
            return Find(c, tx, key);
        });
    }

    public PlanSummary SetStatus(string id, string status, long expectedRevision, string? note = null, string actor = "user")
    {
        if (!PlanStatus.Settable.Contains(status))
            throw Invalid($"status must be one of: {string.Join(", ", PlanStatus.Settable)}.");
        var key = ParseId(id);

        return Write((c, tx) =>
        {
            var plan = Find(c, tx, key);
            if (plan.Status == status) return plan;
            if (plan.Revision != expectedRevision)
                throw new PlanstashException("conflict", "The plan changed since it was read. Call get_plan and decide again.",
                    retryable: true, currentRevision: plan.Revision);

            c.Execute("""
                UPDATE plans SET local_status = $status, local_snapshot = file_status, revision = revision + 1, updated_at = $now
                WHERE id = $id
                """, tx, ("$status", status), ("$now", Sql.Now()), ("$id", key));
            c.AddEvent(tx, key, plan.Status, status, actor, note);
            c.Touch(tx);
            return Find(c, tx, key);
        });
    }

    /// <summary>Every plan, newest id first. For the desktop list, which filters in memory.</summary>
    public IReadOnlyList<PlanSummary> AllPlans()
    {
        using var c = _db.Open();
        return c.Query(SelectPlans + " ORDER BY p.id DESC", Map);
    }

    public IReadOnlyList<string> Roots()
    {
        using var c = _db.Open();
        return c.Query("SELECT path FROM roots ORDER BY path", r => r.GetString(0));
    }

    /// <summary>
    /// Stops tracking a folder. Nothing on disk changes. Its file plans leave the catalog with their history;
    /// plans saved in Planstash are kept without a repository.
    /// </summary>
    public void RemoveRoot(string path) => Write((c, tx) =>
    {
        var id = c.Scalar<long?>("SELECT id FROM roots WHERE path = $p", tx, ("$p", path));
        if (id is null) return false;
        // A running scan would write its results back under the removed folder.
        if (c.Scalar<long>("SELECT COUNT(*) FROM scan_lease WHERE root_id = $r AND expires_at >= $now", tx,
                ("$r", id), ("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds())) > 0)
            throw new PlanstashException("busy", "This folder is being scanned. Try again.", retryable: true);

        const string repos = "(SELECT id FROM repos WHERE root_id = $r)";
        const string files = $"(SELECT id FROM plans WHERE source = 'file' AND repo_id IN {repos})";
        c.Execute($"DELETE FROM events WHERE plan_id IN {files}", tx, ("$r", id));
        c.Execute($"DELETE FROM accesses WHERE plan_id IN {files}", tx, ("$r", id));
        c.Execute($"DELETE FROM plans WHERE source = 'file' AND repo_id IN {repos}", tx, ("$r", id));
        c.Execute($"UPDATE plans SET repo_id = NULL WHERE repo_id IN {repos}", tx, ("$r", id));
        c.Execute("DELETE FROM repos WHERE root_id = $r", tx, ("$r", id));
        c.Execute("DELETE FROM scan_lease WHERE root_id = $r", tx, ("$r", id));
        c.Execute("DELETE FROM roots WHERE id = $r", tx, ("$r", id));
        c.Touch(tx);
        return true;
    });

    /// <summary>Grows with every write by any process; lets an open window notice changes.</summary>
    public long ChangeSequence()
    {
        using var c = _db.Open();
        return c.Scalar<long>("SELECT value FROM meta WHERE key = 'change_seq'");
    }

    /// <summary>The full path of a file plan that can be safely opened, or null.</summary>
    public string? SourceFile(string id)
    {
        using var c = _db.Open();
        var plan = Find(c, null, ParseId(id));
        if (plan.Source != "file") return null;
        var repo = c.Scalar<string>("SELECT path FROM repos WHERE id = $id", null, ("$id", plan.RepoId))!;
        return SafePath.TryRead(repo, plan.Path!) is null ? null : System.IO.Path.GetFullPath(System.IO.Path.Combine(repo, plan.Path!));
    }

    /// <summary>Drops the local choice of a file plan so that the file's own status applies again.</summary>
    public PlanSummary UseSourceStatus(string id, string actor = "user")
    {
        var key = ParseId(id);
        return Write((c, tx) =>
        {
            var plan = Find(c, tx, key);
            if (plan.Source != "file") throw Invalid("Only file plans have a source status.");
            var next = plan.SourceStatus ?? PlanStatus.Unknown;
            var cleared = c.Execute("""
                UPDATE plans SET local_status = NULL, local_snapshot = NULL, revision = revision + 1, updated_at = $now
                WHERE id = $id AND local_status IS NOT NULL
                """, tx, ("$now", Sql.Now()), ("$id", key));
            if (cleared == 0) return plan;
            if (plan.Status != next) c.AddEvent(tx, key, plan.Status, next, actor, null);
            c.Touch(tx);
            return Find(c, tx, key);
        });
    }

    private T Write<T>(Func<SqliteConnection, SqliteTransaction, T> action)
    {
        try
        {
            using var c = _db.Open();
            using var tx = c.BeginTransaction();
            var result = action(c, tx);
            tx.Commit();
            return result;
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)
        {
            throw new PlanstashException("busy", "The catalog is busy. Try again.", retryable: true);
        }
    }

    private static PlanSummary Find(SqliteConnection c, SqliteTransaction? tx, long id) =>
        c.Query(SelectPlans + " WHERE p.id = $id", Map, tx, ("$id", id)).SingleOrDefault()
        ?? throw new PlanstashException("not_found", $"No plan with id PL-{id}.");

    private static PlanSummary Map(SqliteDataReader r) => new(
        $"PL-{r.GetInt64(0)}", r.GetString(1), r.Long(2), r.Text(3), r.GetString(4), r.Text(5),
        r.GetString(6), r.Text(7), r.GetString(8), r.GetInt64(9), r.GetString(10));

    private static void RequireInitialized(SqliteConnection c)
    {
        if (c.Scalar<long>("SELECT (SELECT COUNT(*) FROM roots) + (SELECT COUNT(*) FROM plans)") == 0)
            throw new PlanstashException("not_initialized", "No folder is tracked yet. Run: planstash scan <folder>");
    }

    private static bool Matches(string? query, params string?[] fields) =>
        string.IsNullOrWhiteSpace(query)
        || fields.Any(f => f is not null
            && CultureInfo.InvariantCulture.CompareInfo.IndexOf(f, query.Trim(), CompareOptions.IgnoreCase) >= 0);

    private static long ParseId(string id) =>
        id.StartsWith("PL-", StringComparison.OrdinalIgnoreCase) && long.TryParse(id.AsSpan(3), out var value)
            ? value
            : throw Invalid($"'{id}' is not a plan id. Expected PL-<number>.");

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
