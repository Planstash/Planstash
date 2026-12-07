using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Documents;
using Planstash.Core.Exceptions;
using Planstash.Core.Files;
using Planstash.Core.Models;
using Planstash.Core.Scanning;

namespace Planstash.Core.Services;

internal sealed class PlanService(SqliteDatabase db) : IPlanService
{
    private readonly ConcurrentDictionary<long, (string Hash, string Body)> _bodies = new();

    public IReadOnlySet<string> SearchContent(string query, CompareInfo? compare = null)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        query = query.Trim();
        if (query.Length < 2) return found;
        compare ??= CultureInfo.InvariantCulture.CompareInfo;

        using var c = db.Open();
        var rows = c.Query("""
            SELECT p.id, p.markdown, r.path, p.rel_path, p.content_hash FROM plans p
            LEFT JOIN repos r ON r.id = p.repo_id WHERE p.availability = 'ok'
            """, r => (Id: r.GetInt64(0), Stored: r.Text(1), Repo: r.Text(2), Path: r.Text(3), Hash: r.Text(4)));
        foreach (var row in rows)
        {
            var body = row.Stored;
            if (body is null && row is { Repo: not null, Path: not null, Hash: not null })
            {
                if (_bodies.TryGetValue(row.Id, out var cached) && cached.Hash == row.Hash) body = cached.Body;
                else if (SafePath.TryRead(row.Repo, row.Path) is { } text) _bodies[row.Id] = (row.Hash, body = text);
            }
            if (body is not null && compare.IndexOf(body, query, CompareOptions.IgnoreCase) >= 0)
                found.Add(PlanId.Format(row.Id));
        }
        return found;
    }

    public PlanPage ListPlans(
        long? repoId = null,
        IReadOnlyCollection<string>? statuses = null,
        string? query = null,
        int limit = 25,
        string? cursor = null,
        bool includeMissing = false,
        string? group = null)
    {
        if (limit is < 1 or > 100) throw Invalid("limit must be between 1 and 100.");
        foreach (var status in statuses ?? [])
            if (status != PlanStatus.Unknown && !PlanStatus.Settable.Contains(status))
                throw Invalid($"Unknown status '{status}'.");
        var after = cursor is null ? long.MaxValue : PlanId.Parse(cursor);

        using var c = db.Open();
        CatalogRules.RequireInitialized(c);
        var inText = SearchContent(query ?? "");
        var all = c.Query(PlanQueries.SelectPlans + " ORDER BY p.id DESC", PlanQueries.Map)
            .Where(p => (repoId is null || p.RepoId == repoId)
                && (group is null || string.Equals(p.Group, group.Trim(), StringComparison.OrdinalIgnoreCase))
                && (statuses is not { Count: > 0 } || statuses.Contains(p.Status))
                && (includeMissing || p.Availability != Availability.Missing)
                && (CatalogRules.Matches(query, p.Title, p.Repo, p.Path) || inText.Contains(p.Id)))
            .ToList();
        var rest = all.Where(p => PlanId.Parse(p.Id) < after).ToList();
        var page = rest.Take(limit).ToList();
        return new(page, all.Count, rest.Count > page.Count ? page[^1].Id : null);
    }

    public IReadOnlyList<PlanSummary> AllPlans()
    {
        using var c = db.Open();
        return c.Query(PlanQueries.SelectPlans + " ORDER BY p.id DESC", PlanQueries.Map);
    }

    public PlanDetail GetPlan(string id)
    {
        var key = PlanId.Parse(id);
        using var c = db.Open();
        var plan = PlanQueries.Find(c, null, key);
        var stored = c.Scalar<string>("SELECT markdown FROM plans WHERE id = $id", null, ("$id", key));
        if (plan.Source == "file")
        {
            var repo = c.Scalar<string>("SELECT path FROM repos WHERE id = $id", null, ("$id", plan.RepoId))!;
            stored = SafePath.TryRead(repo, plan.Path!);
        }
        var history = c.Query("SELECT at, from_status, to_status, actor, note FROM events WHERE plan_id = $id ORDER BY id DESC LIMIT 20",
            r => new PlanEvent(r.GetString(0), r.Text(1), r.GetString(2), r.GetString(3), r.Text(4)), null, ("$id", key));
        return new(plan, stored, history, Accesses(c, key), ClaimStore.Notes(c, null, key, 5),
            ClaimStore.Notes(c, null, key, 1, NoteKind.Handoff).FirstOrDefault(),
            Relations.DependenciesOf(c, key), Relations.DependentsOf(c, key));
    }

    public PlanSummary SavePlan(string title, string markdown, long? repoId = null, string? requestId = null, string actor = "user")
    {
        if (string.IsNullOrWhiteSpace(title)) throw Invalid("title is required.");
        if (Encoding.UTF8.GetByteCount(markdown) > ScanLimits.MaxFileBytes) throw Invalid("markdown is larger than 2 MiB.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title.Length}:{title}{repoId}:{markdown}")));

        return db.Write((c, tx) =>
        {
            if (requestId is not null)
            {
                var previous = c.Query("SELECT id, request_hash FROM plans WHERE request_id = $r",
                    r => (Id: r.GetInt64(0), Hash: r.GetString(1)), tx, ("$r", requestId));
                if (previous.Count > 0)
                    return previous[0].Hash == hash
                        ? PlanQueries.Find(c, tx, previous[0].Id)
                        : throw new PlanstashException("conflict", "request_id was already used with different content. Use a new request_id.");
            }
            if (repoId is not null && c.Scalar<long>("SELECT COUNT(*) FROM repos WHERE id = $id", tx, ("$id", repoId)) == 0)
                throw new PlanstashException("not_found", $"No repository with id {repoId}. Call list_repositories.");

            var counted = PlanDocument.Parse(markdown, title);
            var key = c.Scalar<long>("""
                INSERT INTO plans (repo_id, source, title, markdown, local_status, updated_at, request_id, request_hash,
                    tasks_done, tasks_total)
                VALUES ($repo, 'app', $title, $markdown, 'open', $now, $request, $hash, $done, $total) RETURNING id
                """, tx, ("$repo", repoId), ("$title", title.Trim()), ("$markdown", markdown), ("$now", SqlExtensions.Now()),
                ("$request", requestId), ("$hash", hash), ("$done", counted.TasksDone), ("$total", counted.TasksTotal));
            c.AddEvent(tx, key, null, PlanStatus.Open, actor, null);
            c.Touch(tx);
            return PlanQueries.Find(c, tx, key);
        });
    }

    public PlanSummary SetStatus(
        string id, string status, long expectedRevision, string? note = null, string actor = "user", string? claimToken = null)
    {
        if (!PlanStatus.Settable.Contains(status))
            throw Invalid($"status must be one of: {string.Join(", ", PlanStatus.Settable)}.");
        var key = PlanId.Parse(id);

        return db.Write((c, tx) =>
        {
            var plan = PlanQueries.Find(c, tx, key);
            if (plan.Status == status) return plan;
            ClaimStore.RequireOwnership(c, tx, key, claimToken, actor);
            if (plan.Revision != expectedRevision)
                throw new PlanstashException("conflict", "The plan changed since it was read. Call get_plan and decide again.",
                    retryable: true, currentRevision: plan.Revision);

            c.Execute("""
                UPDATE plans SET local_status = $status, local_snapshot = file_status, revision = revision + 1, updated_at = $now
                WHERE id = $id
                """, tx, ("$status", status), ("$now", SqlExtensions.Now()), ("$id", key));
            c.AddEvent(tx, key, plan.Status, status, actor, note);
            if (status != PlanStatus.InProgress) ClaimStore.Release(c, tx, key);
            c.Touch(tx);
            return PlanQueries.Find(c, tx, key);
        });
    }

    public PlanSummary UseSourceStatus(string id, string actor = "user")
    {
        var key = PlanId.Parse(id);
        return db.Write((c, tx) =>
        {
            var plan = PlanQueries.Find(c, tx, key);
            if (plan.Source != "file") throw Invalid("Only file plans have a source status.");
            var next = plan.SourceStatus ?? PlanStatus.Unknown;
            var cleared = c.Execute("""
                UPDATE plans SET local_status = NULL, local_snapshot = NULL, revision = revision + 1, updated_at = $now
                WHERE id = $id AND local_status IS NOT NULL
                """, tx, ("$now", SqlExtensions.Now()), ("$id", key));
            if (cleared == 0) return plan;
            if (plan.Status != next) c.AddEvent(tx, key, plan.Status, next, actor, null);
            c.Touch(tx);
            return PlanQueries.Find(c, tx, key);
        });
    }

    public string? SourceFile(string id)
    {
        using var c = db.Open();
        var plan = PlanQueries.Find(c, null, PlanId.Parse(id));
        if (plan.Source != "file") return null;
        var repo = c.Scalar<string>("SELECT path FROM repos WHERE id = $id", null, ("$id", plan.RepoId))!;
        return SafePath.TryRead(repo, plan.Path!) is null ? null : System.IO.Path.GetFullPath(System.IO.Path.Combine(repo, plan.Path!));
    }

    private static List<PlanAccess> Accesses(SqliteConnection c, long id) => AccessLog.Read(c, id);

    private static PlanstashException Invalid(string message) => new("invalid_input", message);
}
