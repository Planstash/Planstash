using Microsoft.Data.Sqlite;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>Reconciles what was found on disk with the catalog, in one short transaction.</summary>
internal sealed class ScanResultWriter(SqliteDatabase db)
{
    public ScanReport Apply(string root, long rootId, List<ScannedRepository> repos, string? rootError, List<string> issues)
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
            var relative = RepositoryWalker.Relative(root, repo.Path);
            c.Execute("INSERT OR IGNORE INTO repos (root_id, path, rel_path, name) VALUES ($r, $p, $rel, $n)", tx,
                ("$r", rootId), ("$p", repo.Path), ("$rel", relative), ("$n", Path.GetFileName(repo.Path)));
            // A repository left behind by a removed folder is taken over by the folder that finds it now.
            c.Execute("""
                UPDATE repos SET root_id = $r, rel_path = $rel
                WHERE path = $p AND root_id IN (SELECT id FROM roots WHERE removed_at IS NOT NULL)
                """, tx, ("$r", rootId), ("$rel", relative), ("$p", repo.Path));
            var (repoId, owner) = c.Query("SELECT id, root_id FROM repos WHERE path = $p",
                r => (r.GetInt64(0), r.GetInt64(1)), tx, ("$p", repo.Path))[0];
            if (owner != rootId) continue; // Already tracked through an overlapping root.

            var known = c.Query("""
                SELECT id, rel_path, content_hash, size, mtime, title, file_status, local_status, local_snapshot, availability
                FROM plans WHERE repo_id = $r AND source = 'file'
                """, r => new KnownPlan(r.GetInt64(0), r.GetString(1), r.Text(2), r.Long(3), r.Long(4), r.GetString(5),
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
                var matches = gone.Where(k => repo.Reachable && k.Hash == file.Hash && k.Size > 0 && !IsUnder(repo.Unreadable, k.Path)
                    && PathPattern.IsTracked(k.Path, repo.Rules)).ToList();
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
                    INSERT INTO plans (repo_id, source, title, rel_path, content_hash, size, mtime, file_status, updated_at,
                        tasks_done, tasks_total)
                    VALUES ($r, 'file', $t, $p, $h, $s, $m, $fs, $now, $done, $total) RETURNING id
                    """, tx, ("$r", repoId), ("$t", document.Title), ("$p", file.Path), ("$h", file.Hash), ("$s", file.Size),
                    ("$m", file.Mtime), ("$fs", document.Status), ("$now", new DateTime(file.Mtime, DateTimeKind.Utc).ToString("O")),
                    ("$done", document.TasksDone), ("$total", document.TasksTotal));
                c.AddEvent(tx, id, null, document.Status ?? PlanStatus.Unknown, "file", null);
                added++;
                changes++;
            }

            foreach (var old in gone.Where(k => !rebound.Contains(k.Id)))
            {
                var availability = !PathPattern.IsTracked(old.Path, repo.Rules) ? Availability.Excluded
                    : !repo.Reachable || rootError is not null || IsUnder(repo.Unreadable, old.Path) ? Availability.Unavailable
                    : Availability.Missing;
                if (availability == old.Availability) continue;
                c.Execute("UPDATE plans SET availability = $a WHERE id = $id", tx, ("$a", availability), ("$id", old.Id));
                missing += availability == Availability.Missing ? 1 : 0;
                changes++;
            }
        }

        var now = SqlExtensions.Now();
        c.Execute("""
            UPDATE roots SET last_attempt_at = $now, last_error = $e,
                last_success_at = CASE WHEN $e IS NULL THEN $now ELSE last_success_at END
            WHERE id = $id
            """, tx, ("$now", now), ("$e", rootError), ("$id", rootId));
        if (changes > 0) c.Touch(tx);
        tx.Commit();

        return new(root, rootError is null, repos.Count(r => r.Reachable), repos.Sum(r => r.Files.Count),
            added, updated, moved, missing, issues);

        (bool Content, bool Any) Update(SqliteConnection connection, SqliteTransaction transaction, KnownPlan old, FoundFile file)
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
                    availability = 'ok', revision = revision + $bump, tasks_done = $done, tasks_total = $total,
                    -- Reading an unchanged file again must not make old work look recent.
                    updated_at = CASE WHEN content_hash IS $h THEN updated_at ELSE $now END
                WHERE id = $id
                """, transaction, ("$t", document.Title), ("$h", file.Hash), ("$s", file.Size), ("$m", file.Mtime),
                ("$fs", document.Status), ("$l", local), ("$bump", statusChanged ? 1 : 0),
                ("$now", new DateTime(file.Mtime, DateTimeKind.Utc).ToString("O")), ("$id", old.Id),
                ("$done", document.TasksDone), ("$total", document.TasksTotal));
            if (statusChanged) connection.AddEvent(transaction, old.Id, before, after, "file", null);
            // Finished work is nobody's to hold.
            if (statusChanged && after is PlanStatus.Closed or PlanStatus.Cancelled)
                ClaimStore.Release(connection, transaction, old.Id);

            var content = old.Hash != file.Hash;
            return (content, content || statusChanged || old.Availability != Availability.Ok);
        }
    }

    private static bool IsUnder(List<string> unreadable, string path) =>
        unreadable.Any(u => u == "./" || (u.EndsWith('/') ? path.StartsWith(u, StringComparison.Ordinal) : path == u));
}
