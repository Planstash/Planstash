using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Documents;
using Planstash.Core.Files;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

// Paths come from the plan text and are checked on disk with SafePath. Git is only read, in the plan's tracked
// repository, for its log: which commits touched a referenced path after the plan's text last changed. References
// are cached by plan revision, history by the checked-out commit.
internal sealed class StalenessService(CatalogDatabase database, IProcessRunner processes) : IStalenessService
{
    private const int MaxCommits = 1000;
    private readonly ConcurrentDictionary<string, KnownReferences> _references = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, History> _histories = new(StringComparer.Ordinal);

    private sealed record KnownReferences(long Revision, string UpdatedAt, IReadOnlyList<string> Paths);

    // Latest holds the newest commit time of each file that a commit since Since touched.
    private sealed record History(string Head, DateTimeOffset Since, Dictionary<string, DateTimeOffset> Latest);

    public IReadOnlyDictionary<string, PlanStaleness> ForPlans(IEnumerable<PlanSummary> plans)
    {
        var candidates = plans.Where(p => p.RepoId is not null && p.Availability == Availability.Ok
            && (p.Status is PlanStatus.Open or PlanStatus.InProgress)).ToList();
        var result = new Dictionary<string, PlanStaleness>(StringComparer.Ordinal);
        if (candidates.Count == 0) return result;

        using var db = database.Open();
        var ids = candidates.Select(p => p.RepoId!.Value).Distinct().ToList();
        var roots = db.Repos.AsNoTracking().Where(r => ids.Contains(r.Id)).ToDictionary(r => r.Id, r => r.Path);

        var judged = new List<(PlanSummary Plan, string Root, List<string> Present, List<string> Missing)>();
        foreach (var plan in candidates)
        {
            if (!roots.TryGetValue(plan.RepoId!.Value, out var root)) continue;
            var present = new List<string>();
            var missing = new List<string>();
            foreach (var path in ReferencedPaths(db, plan, root))
            {
                var exists = SafePath.Exists(root, path);
                if (exists is null) continue;
                (exists == true ? present : missing).Add(path);
            }
            if (present.Count + missing.Count > 0) judged.Add((plan, root, present, missing));
        }

        foreach (var repository in judged.GroupBy(j => j.Root, StringComparer.Ordinal))
        {
            var times = repository.Select(j => Updated(j.Plan)).OfType<DateTimeOffset>().ToList();
            var history = times.Count == 0 ? null : Load(repository.Key, times.Min());
            foreach (var (plan, _, present, missing) in repository)
            {
                var changed = Changed(present, Updated(plan), history);
                result[plan.Id] = new PlanStaleness(present.Count + missing.Count, missing.Count, changed.Count,
                    missing.Take(StalenessRules.ListLimit).ToList(), changed.Take(StalenessRules.ListLimit).ToList());
            }
        }
        return result;
    }

    private IReadOnlyList<string> ReferencedPaths(PlanstashDbContext db, PlanSummary plan, string root)
    {
        if (_references.TryGetValue(plan.Id, out var known) && known.Revision == plan.Revision && known.UpdatedAt == plan.UpdatedAt)
            return known.Paths;

        string? body;
        if (plan.Source == PlanSource.File)
            body = plan.Path is null ? null : SafePath.TryRead(root, plan.Path);
        else
        {
            var key = PlanId.Parse(plan.Id);
            body = db.Plans.AsNoTracking().Where(p => p.Id == key).Select(p => p.Markdown).FirstOrDefault();
        }

        IReadOnlyList<string> paths = body is null
            ? []
            : PlanReferences.Find(body).Where(path => path != plan.Path).ToList();
        _references[plan.Id] = new(plan.Revision, plan.UpdatedAt, paths);
        return paths;
    }

    private History? Load(string root, DateTimeOffset since)
    {
        // Without its own .git, Git would answer for whatever repository surrounds the folder.
        if (!Path.Exists(Path.Combine(root, ".git"))) return null;
        try
        {
            var head = Git(root, "rev-parse", "--verify", "-q", "HEAD").Trim();
            if (_histories.TryGetValue(root, out var known) && known.Head == head && known.Since <= since) return known;

            var output = Git(root, "-c", "core.quotePath=false", "log", "--no-renames", "--no-show-signature", "--name-only",
                "--format=%x1e%cI", "-n", MaxCommits.ToString(CultureInfo.InvariantCulture),
                $"--since={since.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)}");
            var latest = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
            foreach (var record in output.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
            {
                var lines = record.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (lines.Length == 0 || !DateTimeOffset.TryParse(lines[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                    continue;
                // Newest first, so the first commit that touched a file is its latest.
                foreach (var file in lines[1..]) latest.TryAdd(file, at);
            }
            var history = new History(head, since, latest);
            _histories[root] = history;
            return history;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static List<string> Changed(IEnumerable<string> present, DateTimeOffset? after, History? history)
    {
        if (history is null || after is not { } since) return [];
        return present.Where(path => IsChanged(path, since, history.Latest)).ToList();
    }

    // A folder counts as changed when anything under it changed.
    private static bool IsChanged(string path, DateTimeOffset after, Dictionary<string, DateTimeOffset> latest) =>
        path.EndsWith('/')
            ? latest.Any(entry => entry.Key.StartsWith(path, StringComparison.Ordinal) && entry.Value > after)
            : latest.TryGetValue(path, out var at) && at > after;

    private static DateTimeOffset? Updated(PlanSummary plan) =>
        DateTimeOffset.TryParse(plan.UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    private string Git(string root, params string[] arguments) =>
        processes.Run("git", ["--no-pager", "--no-optional-locks", "-C", root, .. arguments]);
}
