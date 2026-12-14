using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ConflictService(CatalogDatabase database, IChangedFiles changes, IRepositoryService repositories) : IConflictService
{
    private const int MaxSharedFiles = 10;
    // Git is asked about at most this many claims per repository in one call, so a large catalog stays fast.
    private const int MaxClaimsPerRepository = 20;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, IReadOnlyList<string>?> _files = new(StringComparer.Ordinal);
    private string? _scan;

    public IReadOnlyList<PlanConflict> ForPlan(string id)
    {
        var key = PlanId.Parse(id);
        var claimed = Claimed();
        if (claimed.FirstOrDefault(p => PlanId.Parse(p.Id) == key) is not { RepoId: not null } mine) return [];
        if (Files(mine) is not { Count: > 0 } own) return [];

        var ours = own.ToHashSet(StringComparer.Ordinal);
        var found = new List<PlanConflict>();
        foreach (var other in Peers(claimed, mine.RepoId!.Value).Where(p => p.Id != mine.Id))
        {
            if (Files(other) is not { } theirs) continue;
            var shared = theirs.Where(ours.Contains).ToList();
            if (shared.Count == 0) continue;
            found.Add(new(other.Id, other.Title, other.Claim!.Actor, other.Claim.SessionLabel,
                shared.Take(MaxSharedFiles).ToList(), shared.Count));
        }
        return found;
    }

    public IReadOnlyList<PlanOverlap> Overlaps()
    {
        var claimed = Claimed();
        var found = new List<PlanOverlap>();
        foreach (var repo in claimed.Select(p => p.RepoId).OfType<long>().Distinct().Order())
        {
            var peers = Peers(claimed, repo)
                .Select(p => (Plan: p, Files: Files(p)))
                .Where(p => p.Files is { Count: > 0 })
                .ToList();
            for (var i = 0; i < peers.Count; i++)
            {
                for (var j = i + 1; j < peers.Count; j++)
                {
                    var first = peers[i];
                    var second = peers[j];
                    var theirs = second.Files!.ToHashSet(StringComparer.Ordinal);
                    var shared = first.Files!.Where(theirs.Contains).ToList();
                    if (shared.Count == 0) continue;
                    found.Add(new(repo, first.Plan.Repo ?? "", first.Plan.Id, first.Plan.Claim!.Actor,
                        second.Plan.Id, second.Plan.Claim!.Actor, shared.Take(MaxSharedFiles).ToList(), shared.Count));
                }
            }
        }
        return found;
    }

    // Only plans this caller may see take part, and only while their claim has not expired.
    private List<PlanSummary> Claimed()
    {
        using var db = database.Open();
        return PlanQueries.Summaries(db, PlanQueries.Visible(db))
            .Where(p => p.Claim is { IsStale: false } && p.RepoId is not null && p.Availability != Availability.Missing)
            .ToList();
    }

    // The claims of one repository, lowest id first.
    private static List<PlanSummary> Peers(IEnumerable<PlanSummary> claimed, long repo) =>
        claimed.Where(p => p.RepoId == repo).OrderBy(p => PlanId.Parse(p.Id)).Take(MaxClaimsPerRepository).ToList();

    // Git answers are kept until the catalog is scanned again, which is when a worktree is likely to have changed.
    private IReadOnlyList<string>? Files(PlanSummary plan)
    {
        var scan = repositories.LastScanAt();
        var key = $"{plan.Id}\n{plan.Claim!.ClaimedAt}\n{plan.Claim.Branch}\n{plan.Claim.Worktree}";
        lock (_gate)
        {
            if (_scan != scan)
            {
                _files.Clear();
                _scan = scan;
            }
            if (_files.TryGetValue(key, out var known)) return known;
        }
        var files = changes.ChangedSinceClaim(plan);
        lock (_gate)
        {
            if (_scan == scan) _files[key] = files;
        }
        return files;
    }
}
