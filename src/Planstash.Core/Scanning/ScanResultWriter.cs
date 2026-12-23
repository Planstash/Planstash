using Planstash.Core.Data;
using Planstash.Core.Data.Entities;
using Planstash.Core.Models;

namespace Planstash.Core.Scanning;

/// <summary>Reconciles what was found on disk with the catalog, in one short transaction.</summary>
internal sealed class ScanResultWriter(CatalogDatabase database)
{
    private sealed class Counts
    {
        public int Added;
        public int Updated;
        public int Moved;
        public int Missing;
        public int Changes;
    }

    public ScanReport Apply(string root, long rootId, List<ScannedRepository> repos, string? rootError, List<string> issues)
    {
        var counts = database.Write(db =>
        {
            var result = new Counts();
            foreach (var repo in repos)
            {
                if (Owned(db, root, rootId, repo.Path) is { } entity) Reconcile(db, entity, repo, rootError, result);
            }

            var now = ContextExtensions.Now();
            var tracked = db.Roots.Single(r => r.Id == rootId);
            tracked.LastAttemptAt = now;
            tracked.LastError = rootError;
            if (rootError is null) tracked.LastSuccessAt = now;
            db.SaveChanges();
            if (result.Changes > 0) db.Touch();
            return result;
        });

        return new(root, rootError is null, repos.Count(r => r.Reachable), repos.Sum(r => r.Files.Count),
            counts.Added, counts.Updated, counts.Moved, counts.Missing, issues);
    }

    // Null when the repository is already tracked through an overlapping root.
    private static RepoEntity? Owned(PlanstashDbContext db, string root, long rootId, string path)
    {
        var relative = RepositoryWalker.Relative(root, path);
        var repo = db.Repos.FirstOrDefault(r => r.Path == path);
        if (repo is null)
        {
            db.Repos.Add(repo = new RepoEntity { RootId = rootId, Path = path, RelPath = relative, Name = Path.GetFileName(path) });
            db.SaveChanges();
        }
        else if (repo.RootId != rootId && db.Roots.Any(r => r.Id == repo.RootId && r.RemovedAt != null))
        {
            // A repository left behind by a removed folder is taken over by the folder that finds it now.
            repo.RootId = rootId;
            repo.RelPath = relative;
            db.SaveChanges();
        }
        return repo.RootId == rootId ? repo : null;
    }

    private static void Reconcile(PlanstashDbContext db, RepoEntity repository, ScannedRepository repo, string? rootError, Counts counts)
    {
        // Read inside the write transaction, so a status set during the walk is not overwritten.
        var entities = db.Plans.Where(p => p.RepoId == repository.Id && p.Source == PlanSource.File).ToList();
        var byPath = entities.ToDictionary(p => p.RelPath!, StringComparer.Ordinal);
        var seen = repo.Files.Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
        var gone = entities.Where(p => !seen.Contains(p.RelPath!)).ToList();
        var fresh = repo.Files.Where(f => !byPath.ContainsKey(f.Path)).ToList();
        var rebound = new HashSet<long>();

        foreach (var file in repo.Files)
        {
            if (byPath.TryGetValue(file.Path, out var known))
            {
                var change = Update(db, known, file);
                counts.Updated += change.Content ? 1 : 0;
                counts.Changes += change.Any ? 1 : 0;
                continue;
            }

            // A move keeps its ID only when exactly one lost record and one new file share the content.
            var matches = gone.Where(p => repo.Reachable && p.ContentHash == file.Hash && p.Size > 0
                && !IsUnder(repo.Unreadable, p.RelPath!) && PathPattern.IsTracked(p.RelPath!, repo.Rules, repository.Name)).ToList();
            if (matches.Count == 1 && fresh.Count(f => f.Hash == file.Hash) == 1)
            {
                matches[0].RelPath = file.Path;
                Update(db, matches[0], file);
                db.SaveChanges();
                rebound.Add(matches[0].Id);
                counts.Moved++;
                counts.Changes++;
                continue;
            }

            if (file.Document is not { } document) continue;
            var plan = new PlanEntity
            {
                RepoId = repository.Id,
                Source = PlanSource.File,
                Title = document.Title,
                RelPath = file.Path,
                ContentHash = file.Hash,
                Size = file.Size,
                Mtime = file.Mtime,
                FileStatus = document.Status,
                UpdatedAt = Modified(file),
                TasksDone = document.TasksDone,
                TasksTotal = document.TasksTotal,
            };
            db.Plans.Add(plan);
            db.SaveChanges();
            db.AddEvent(plan.Id, null, document.Status ?? PlanStatus.Unknown, "file", null);
            VersionStore.Record(db, plan.Id, file.Text!);
            counts.Added++;
            counts.Changes++;
        }

        foreach (var plan in gone.Where(p => !rebound.Contains(p.Id)))
        {
            var availability = !PathPattern.IsTracked(plan.RelPath!, repo.Rules, repository.Name) ? Availability.Excluded
                : !repo.Reachable || rootError is not null || IsUnder(repo.Unreadable, plan.RelPath!) ? Availability.Unavailable
                : Availability.Missing;
            if (availability == plan.Availability) continue;
            plan.Availability = availability;
            counts.Missing += availability == Availability.Missing ? 1 : 0;
            counts.Changes++;
        }
        db.SaveChanges();
    }

    private static (bool Content, bool Any) Update(PlanstashDbContext db, PlanEntity plan, FoundFile file)
    {
        // A null document means the file did not change since the last scan.
        if (file.Document is not { } document) return (false, false);

        var before = plan.LocalStatus ?? plan.FileStatus ?? PlanStatus.Unknown;
        // A new recognised value in the file supersedes an older local choice.
        if (plan.LocalStatus is not null && document.Status is not null && document.Status != plan.LocalSnapshot)
            plan.LocalStatus = null;
        if (plan.LocalStatus is null) plan.LocalSnapshot = null;
        var after = plan.LocalStatus ?? document.Status ?? PlanStatus.Unknown;
        var statusChanged = before != after;
        var content = plan.ContentHash != file.Hash;
        var reappeared = plan.Availability != Availability.Ok;
        VersionStore.Record(db, plan.Id, file.Text!);

        // Reading an unchanged file again must not make old work look recent.
        if (content) plan.UpdatedAt = Modified(file);
        plan.Title = document.Title;
        (plan.ContentHash, plan.Size, plan.Mtime) = (file.Hash, file.Size, file.Mtime);
        plan.FileStatus = document.Status;
        (plan.TasksDone, plan.TasksTotal) = (document.TasksDone, document.TasksTotal);
        plan.Availability = Availability.Ok;
        if (statusChanged)
        {
            plan.Revision++;
            db.AddEvent(plan.Id, before, after, "file", null);
            // Finished work is nobody's to hold.
            if (after is PlanStatus.Closed or PlanStatus.Cancelled) ClaimStore.Release(db, plan.Id);
        }
        return (content, content || statusChanged || reappeared);
    }

    private static string Modified(FoundFile file) => new DateTime(file.Mtime, DateTimeKind.Utc).ToString("O");

    private static bool IsUnder(List<string> unreadable, string path) =>
        unreadable.Any(u => u == "./" || (u.EndsWith('/') ? path.StartsWith(u, StringComparison.Ordinal) : path == u));
}
