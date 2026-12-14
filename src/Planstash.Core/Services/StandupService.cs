using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class StandupService(IActivityService activity, IPlanService plans, TimeProvider clock) : IStandupService
{
    public StandupReport Report(DateTimeOffset since, long? repoId = null)
    {
        var entries = activity.Recent(limit: 5000, since: since)
            .Where(e => !e.IsHidden && (repoId is null || e.RepoId == repoId))
            .ToList();
        var unfinished = Unfinished(repoId).ToList();
        var stuck = activity.Summarize(1).Stuck
            .Where(s => repoId is null || s.Plan.RepoId == repoId)
            .ToList();
        var inProgress = unfinished.Where(p => p.Status == PlanStatus.InProgress).ToList();
        var blocked = unfinished.Where(p => p.BlockedBy.Count > 0).ToList();

        var notes = new Dictionary<string, string?>(StringComparer.Ordinal);
        string? LastNote(string id)
        {
            if (!notes.TryGetValue(id, out var note))
            {
                note = plans.GetPlan(id).Notes
                    .OrderByDescending(n => n.At, StringComparer.Ordinal)
                    .Select(n => n.Body)
                    .FirstOrDefault();
                notes[id] = note;
            }
            return note;
        }

        var repositories = entries.Select(e => (e.RepoId, e.Repo))
            .Concat(unfinished.Select(p => (p.RepoId, p.Repo)))
            .Distinct()
            .OrderBy(r => r.Repo is null)
            .ThenBy(r => r.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(key => new StandupRepository(key.RepoId, key.Repo,
                Entries(entries, key.RepoId, key.Repo, ActivityService.IsClosing),
                Entries(entries, key.RepoId, key.Repo, ActivityService.IsOpening),
                inProgress.Where(p => p.RepoId == key.RepoId && p.Repo == key.Repo)
                    .Select(p => new StandupPlan(p.Id, p.Title, p.Claim?.Actor, p.Claim?.ClaimedAt, LastNote(p.Id),
                        p.Claim?.IsStale == true, []))
                    .ToList(),
                stuck.Where(s => s.Plan.RepoId == key.RepoId && s.Plan.Repo == key.Repo)
                    .Select(s => new StandupPlan(s.Plan.Id, s.Plan.Title, s.Plan.Claim?.Actor, s.LastActivityAt,
                        LastNote(s.Plan.Id), s.HasStaleClaim, []))
                    .ToList(),
                blocked.Where(p => p.RepoId == key.RepoId && p.Repo == key.Repo)
                    .Select(p => new StandupPlan(p.Id, p.Title, p.Claim?.Actor, null, null, false, p.BlockedBy))
                    .ToList()))
            .Where(r => r.Closed.Count + r.Opened.Count + r.InProgress.Count + r.Stuck.Count + r.Blocked.Count > 0)
            .ToList();

        return new StandupReport(
            since.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            clock.GetUtcNow().UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            repositories);
    }

    private static List<StandupPlan> Entries(
        List<ActivityEntry> entries, long? repoId, string? repo, Func<ActivityEntry, bool> kind) =>
        entries.Where(e => e.RepoId == repoId && e.Repo == repo && kind(e))
            .Select(e => new StandupPlan(e.PlanId, e.PlanTitle, e.Actor, e.At, null, false, []))
            .ToList();

    // Every unfinished plan, page by page; the lists are small, but a catalog can be large.
    private IEnumerable<PlanSummary> Unfinished(long? repoId)
    {
        string? cursor = null;
        do
        {
            var page = plans.ListPlans(repoId, [PlanStatus.Open, PlanStatus.InProgress, PlanStatus.Unknown],
                limit: 100, cursor: cursor);
            foreach (var plan in page.Plans) yield return plan;
            cursor = page.NextCursor;
        } while (cursor is not null);
    }
}
