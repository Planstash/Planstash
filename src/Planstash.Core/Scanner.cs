using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Planstash.Core;

/// <summary>Read-only walk of a root folder, followed by one short write transaction.</summary>
internal sealed partial class Scanner(Database db)
{
    public const int MaxFileBytes = 2 * 1024 * 1024;
    private const int MaxDiscoveryDepth = 5;

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "node_modules", ".venv", "bin", "obj", "dist", "build" };

    public static bool IsSkippedDirectory(string name) => SkippedDirectories.Contains(name);

    private sealed record Known(long Id, string Path, string? Hash, long? Size, long? Mtime, string Title,
        string? FileStatus, string? LocalStatus, string? Snapshot, string Availability);

    private sealed record Found(string Path, string? Hash, long Size, long Mtime, PlanDocument? Document);

    private sealed record Repo(string Path, List<Found> Files, List<string> Unreadable, bool Reachable);

    [GeneratedRegex(@"(?<!\p{L})plan(s|i|ı)?(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlanWord();

    /// <summary>The default plan locations, applied to a '/'-separated path relative to the repository.</summary>
    internal static bool IsPlanCandidate(string relativePath)
    {
        if (!relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = relativePath.Split('/');
        var name = parts[^1];
        if (name.Equals("README.md", StringComparison.OrdinalIgnoreCase)
            || name.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase)) return false;

        var top = parts.Length > 1 ? parts[0].ToLowerInvariant() : null;
        if (top is ".local-planning" or ".planning" or "plans") return true;
        return top is null or "docs" or "local-docs" && PlanWord().IsMatch(Path.GetFileNameWithoutExtension(name));
    }

    public ScanReport Scan(string root, CancellationToken cancellation)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var owner = Guid.NewGuid().ToString("N");
        long rootId;
        using (var c = db.Open())
        {
            if (c.Scalar<long>("SELECT COUNT(*) FROM roots WHERE path = $p", null, ("$p", root)) == 0 && !Directory.Exists(root))
                throw new PlanstashException("invalid_input", $"Folder not found: {root}");
            c.Execute("INSERT OR IGNORE INTO roots (path) VALUES ($p)", null, ("$p", root));
            rootId = c.Scalar<long>("SELECT id FROM roots WHERE path = $p", null, ("$p", root));

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var leased = c.Execute("""
                INSERT INTO scan_lease VALUES ($r, $o, $until)
                ON CONFLICT (root_id) DO UPDATE SET owner = $o, expires_at = $until WHERE expires_at < $now
                """, null, ("$r", rootId), ("$o", owner), ("$until", now + 60), ("$now", now));
            if (leased == 0) return Incomplete(root, "Another Planstash process is scanning this folder.");
        }

        try
        {
            return ScanLeased(root, rootId, cancellation);
        }
        catch (OperationCanceledException)
        {
            return Incomplete(root, "The scan did not finish in time.");
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)
        {
            return Incomplete(root, "The catalog is busy.");
        }
        finally
        {
            using var c = db.Open();
            c.Execute("DELETE FROM scan_lease WHERE root_id = $r AND owner = $o", null, ("$r", rootId), ("$o", owner));
        }
    }

    private static ScanReport Incomplete(string root, string reason) => new(root, false, 0, 0, 0, 0, 0, 0, [reason]);

    private ScanReport ScanLeased(string root, long rootId, CancellationToken cancellation)
    {
        var issues = new List<string>();
        var known = LoadKnown(rootId);
        var rootError = ProbeDirectory(root);

        var paths = new SortedSet<string>(StringComparer.Ordinal);
        if (rootError is null) Discover(root, 0, paths, issues, cancellation);
        // A folder without any Git working copy is tracked as a single folder source.
        if (rootError is null && paths.Count == 0 && known.Count == 0) paths.Add(root);
        paths.UnionWith(known.Keys);

        var repos = paths
            .Select(path => Walk(path, known.GetValueOrDefault(path) ?? [], issues, cancellation))
            .ToList();
        if (rootError is not null) issues.Add(rootError);
        cancellation.ThrowIfCancellationRequested();

        return Apply(root, rootId, repos, rootError, issues);
    }

    private Dictionary<string, List<Known>> LoadKnown(long rootId)
    {
        using var c = db.Open();
        var result = c.Query("SELECT path FROM repos WHERE root_id = $r", r => r.GetString(0), null, ("$r", rootId))
            .ToDictionary(p => p, _ => new List<Known>());
        foreach (var (repo, plan) in c.Query("""
            SELECT r.path, p.id, p.rel_path, p.content_hash, p.size, p.mtime, p.title,
                   p.file_status, p.local_status, p.local_snapshot, p.availability
            FROM plans p JOIN repos r ON r.id = p.repo_id WHERE r.root_id = $r AND p.source = 'file'
            """,
            r => (r.GetString(0), new Known(r.GetInt64(1), r.GetString(2), r.Text(3), r.Long(4), r.Long(5), r.GetString(6),
                r.Text(7), r.Text(8), r.Text(9), r.GetString(10))), null, ("$r", rootId)))
            result[repo].Add(plan);
        return result;
    }

    private static string? ProbeDirectory(string path)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
            entries.MoveNext();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Describe(path, e);
        }
    }

    private static string Describe(string path, Exception e) =>
        e is UnauthorizedAccessException && OperatingSystem.IsMacOS()
            ? $"{path}: permission denied. Allow the app that starts Planstash under System Settings > Privacy & Security > Files and Folders."
            : $"{path}: {e.Message}";

    private static void Discover(string directory, int depth, SortedSet<string> found, List<string> issues, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var marker = Path.Combine(directory, ".git");
        if (Directory.Exists(marker))
        {
            found.Add(directory);
            return;
        }
        if (File.Exists(marker))
        {
            if (IsLinkedCheckout(marker)) issues.Add($"{directory}: worktree or submodule, not included by default.");
            else found.Add(directory);
            return;
        }
        if (depth >= MaxDiscoveryDepth) return;

        try
        {
            foreach (var child in new DirectoryInfo(directory).EnumerateDirectories())
                if (child.LinkTarget is null && !SkippedDirectories.Contains(child.Name))
                    Discover(child.FullName, depth + 1, found, issues, cancellation);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            issues.Add(Describe(directory, e));
        }
    }

    private static bool IsLinkedCheckout(string marker)
    {
        try
        {
            var target = File.ReadAllText(marker).Replace('\\', '/');
            return target.Contains("/.git/worktrees/") || target.Contains("/.git/modules/");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Repo Walk(string repo, List<Known> known, List<string> issues, CancellationToken cancellation)
    {
        var files = new List<Found>();
        var unreadable = new List<string>();
        if (ProbeDirectory(repo) is { } error)
        {
            issues.Add(error);
            return new(repo, files, unreadable, Reachable: false);
        }

        var byPath = known.ToDictionary(k => k.Path, StringComparer.Ordinal);
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(repo)]);
        while (pending.TryPop(out var directory))
        {
            cancellation.ThrowIfCancellationRequested();
            FileSystemInfo[] entries;
            try
            {
                entries = directory.GetFileSystemInfos();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                issues.Add(Describe(directory.FullName, e));
                unreadable.Add(Relative(repo, directory.FullName) + "/");
                continue;
            }

            foreach (var entry in entries)
            {
                if (entry.LinkTarget is not null) continue;
                if (entry is DirectoryInfo child)
                {
                    // Nested working copies are their own sources.
                    if (!SkippedDirectories.Contains(child.Name) && !Path.Exists(Path.Combine(child.FullName, ".git")))
                        pending.Push(child);
                    continue;
                }

                var relative = Relative(repo, entry.FullName);
                if (!IsPlanCandidate(relative)) continue;
                var file = (FileInfo)entry;
                try
                {
                    var mtime = file.LastWriteTimeUtc.Ticks;
                    if (byPath.TryGetValue(relative, out var old) && old.Size == file.Length && old.Mtime == mtime
                        && old.Availability == Availability.Ok)
                    {
                        files.Add(new(relative, old.Hash, file.Length, mtime, null));
                    }
                    else if (file.Length > MaxFileBytes)
                    {
                        issues.Add($"{file.FullName}: larger than 2 MiB, skipped.");
                        unreadable.Add(relative);
                    }
                    else
                    {
                        var bytes = File.ReadAllBytes(file.FullName);
                        var document = PlanDocument.Parse(Encoding.UTF8.GetString(bytes), Path.GetFileNameWithoutExtension(file.Name));
                        files.Add(new(relative, Convert.ToHexString(SHA256.HashData(bytes)), file.Length, mtime, document));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    issues.Add(Describe(file.FullName, e));
                    unreadable.Add(relative);
                }
            }
        }
        return new(repo, files, unreadable, Reachable: true);
    }

    private static string Relative(string repo, string path) => Path.GetRelativePath(repo, path).Replace('\\', '/');

    private ScanReport Apply(string root, long rootId, List<Repo> repos, string? rootError, List<string> issues)
    {
        int added = 0, updated = 0, moved = 0, missing = 0, changes = 0;
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        // Reload inside the write transaction so a status set during the walk is not overwritten.
        var current = c.Query("""
            SELECT p.id, p.local_status, p.local_snapshot FROM plans p JOIN repos r ON r.id = p.repo_id
            WHERE r.root_id = $r AND p.source = 'file'
            """, r => (Id: r.GetInt64(0), Local: r.Text(1), Snapshot: r.Text(2)), tx, ("$r", rootId))
            .ToDictionary(x => x.Id);

        foreach (var repo in repos)
        {
            var relative = Relative(root, repo.Path);
            c.Execute("INSERT OR IGNORE INTO repos (root_id, path, rel_path, name) VALUES ($r, $p, $rel, $n)", tx,
                ("$r", rootId), ("$p", repo.Path), ("$rel", relative), ("$n", Path.GetFileName(repo.Path)));
            var (repoId, owner) = c.Query("SELECT id, root_id FROM repos WHERE path = $p",
                r => (r.GetInt64(0), r.GetInt64(1)), tx, ("$p", repo.Path))[0];
            if (owner != rootId) continue; // Already tracked through an overlapping root.

            var known = c.Query("""
                SELECT id, rel_path, content_hash, size, mtime, title, file_status, local_status, local_snapshot, availability
                FROM plans WHERE repo_id = $r AND source = 'file'
                """, r => new Known(r.GetInt64(0), r.GetString(1), r.Text(2), r.Long(3), r.Long(4), r.GetString(5),
                    r.Text(6), r.Text(7), r.Text(8), r.GetString(9)), tx, ("$r", repoId))
                .ToDictionary(k => k.Path, StringComparer.Ordinal);

            var seen = repo.Files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
            var gone = known.Values.Where(k => !seen.Contains(k.Path)).ToList();
            var fresh = repo.Files.Where(f => !known.ContainsKey(f.Path)).ToList();
            var rebound = new HashSet<long>();

            foreach (var file in repo.Files)
            {
                if (known.TryGetValue(file.Path, out var old))
                {
                    var change = Update(c, tx, old, file);
                    updated += change.Content ? 1 : 0;
                    changes += change.Any ? 1 : 0;
                    continue;
                }

                // A move keeps its ID only when exactly one lost record and one new file share the content.
                var matches = gone.Where(k => repo.Reachable && k.Hash == file.Hash && k.Size > 0 && !IsUnder(repo.Unreadable, k.Path)).ToList();
                if (matches.Count == 1 && fresh.Count(f => f.Hash == file.Hash) == 1)
                {
                    c.Execute("UPDATE plans SET rel_path = $p WHERE id = $id", tx, ("$p", file.Path), ("$id", matches[0].Id));
                    Update(c, tx, matches[0], file);
                    rebound.Add(matches[0].Id);
                    moved++;
                    changes++;
                    continue;
                }

                var document = file.Document!;
                var id = c.Scalar<long>("""
                    INSERT INTO plans (repo_id, source, title, rel_path, content_hash, size, mtime, file_status, updated_at)
                    VALUES ($r, 'file', $t, $p, $h, $s, $m, $fs, $now) RETURNING id
                    """, tx, ("$r", repoId), ("$t", document.Title), ("$p", file.Path), ("$h", file.Hash), ("$s", file.Size),
                    ("$m", file.Mtime), ("$fs", document.Status), ("$now", new DateTime(file.Mtime, DateTimeKind.Utc).ToString("O")));
                c.AddEvent(tx, id, null, document.Status ?? PlanStatus.Unknown, "file", null);
                added++;
                changes++;
            }

            foreach (var old in gone.Where(k => !rebound.Contains(k.Id)))
            {
                var availability = !repo.Reachable || rootError is not null || IsUnder(repo.Unreadable, old.Path)
                    ? Availability.Unavailable
                    : Availability.Missing;
                if (availability == old.Availability) continue;
                c.Execute("UPDATE plans SET availability = $a WHERE id = $id", tx, ("$a", availability), ("$id", old.Id));
                missing += availability == Availability.Missing ? 1 : 0;
                changes++;
            }
        }

        var now = Sql.Now();
        c.Execute("""
            UPDATE roots SET last_attempt_at = $now, last_error = $e,
                last_success_at = CASE WHEN $e IS NULL THEN $now ELSE last_success_at END
            WHERE id = $id
            """, tx, ("$now", now), ("$e", rootError), ("$id", rootId));
        if (changes > 0) c.Touch(tx);
        tx.Commit();

        return new(root, rootError is null, repos.Count(r => r.Reachable), repos.Sum(r => r.Files.Count),
            added, updated, moved, missing, issues);

        (bool Content, bool Any) Update(SqliteConnection connection, SqliteTransaction transaction, Known old, Found file)
        {
            if (file.Document is not { } document)
                return (false, false);

            var (_, local, snapshot) = current.GetValueOrDefault(old.Id);
            var before = local ?? old.FileStatus ?? PlanStatus.Unknown;
            // A new recognised value in the file supersedes an older local choice.
            if (local is not null && document.Status is not null && document.Status != snapshot) local = null;
            var after = local ?? document.Status ?? PlanStatus.Unknown;
            var statusChanged = before != after;

            connection.Execute("""
                UPDATE plans SET title = $t, content_hash = $h, size = $s, mtime = $m, file_status = $fs,
                    local_status = $l, local_snapshot = CASE WHEN $l IS NULL THEN NULL ELSE local_snapshot END,
                    availability = 'ok', revision = revision + $bump, updated_at = $now
                WHERE id = $id
                """, transaction, ("$t", document.Title), ("$h", file.Hash), ("$s", file.Size), ("$m", file.Mtime),
                ("$fs", document.Status), ("$l", local), ("$bump", statusChanged ? 1 : 0),
                ("$now", new DateTime(file.Mtime, DateTimeKind.Utc).ToString("O")), ("$id", old.Id));
            if (statusChanged) connection.AddEvent(transaction, old.Id, before, after, "file", null);

            var content = old.Hash != file.Hash;
            return (content, content || statusChanged || old.Availability != Availability.Ok);
        }
    }

    private static bool IsUnder(List<string> unreadable, string path) =>
        unreadable.Any(u => u == "./" || (u.EndsWith('/') ? path.StartsWith(u, StringComparison.Ordinal) : path == u));
}
