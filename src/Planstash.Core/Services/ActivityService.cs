using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ActivityService(CatalogDatabase database, TimeProvider clock) : IActivityService
{
    private static readonly TimeSpan StuckAfter = TimeSpan.FromDays(7);

    /// <summary>One record of any kind, before it is joined with its plan.</summary>
    private sealed record Item(string At, string Actor, string Kind, long PlanId, string? From, string? To, string? Detail);

    public IReadOnlyList<ActivityEntry> Recent(bool includeReadsAndFound = false, int limit = 500, DateTimeOffset? since = null)
    {
        using var db = database.Open();
        var sinceText = since?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
        return Join(db, Items(db, sinceText, includeReadsAndFound, Math.Clamp(limit, 1, 5000)));
    }

    public ActivitySummary Summarize(int days)
    {
        days = Math.Clamp(days, 1, 366);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var periodStart = today.AddDays(1 - days);
        var seriesStart = today.AddDays(1 - Math.Max(days, 7));
        var since = seriesStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime()
            .ToString("O", CultureInfo.InvariantCulture);

        using var db = database.Open();
        var entries = Join(db, Items(db, since, includeReadsAndFound: false, limit: int.MaxValue))
            .Select(e => (Entry: e, Day: DateOnly.FromDateTime(Time(e.At).ToLocalTime())))
            .ToList();
        var inPeriod = entries.Where(e => e.Day >= periodStart).Select(e => e.Entry).ToList();
        var daily = Enumerable.Range(0, today.DayNumber - seriesStart.DayNumber + 1)
            .Select(i => seriesStart.AddDays(i))
            .Select(day => new DailyCount(day,
                entries.Count(e => e.Day == day && IsOpening(e.Entry)),
                entries.Count(e => e.Day == day && IsClosing(e.Entry))))
            .ToList();
        var actors = inPeriod.GroupBy(e => e.Actor)
            .Select(g => new ActorCount(g.Key, g.Count(), g.Count(IsClosing)))
            .OrderByDescending(a => a.Actions)
            .ToList();

        var current = PlanQueries.Summaries(db, PlanQueries.Visible(db))
            .Where(p => p.Availability != Availability.Missing)
            .ToList();
        return new(inPeriod.Count(IsOpening), inPeriod.Count(IsClosing),
            current.Count(p => p.Status == PlanStatus.InProgress), Stuck(current), actors, daily);
    }

    public IReadOnlyList<RepositoryStatus> Repositories()
    {
        using var db = database.Open();
        var plans = PlanQueries.Summaries(db, PlanQueries.Visible(db))
            .Where(p => p.Availability != Availability.Missing)
            .ToList();
        var stuck = Stuck(plans).Select(s => s.Plan.Id).ToHashSet(StringComparer.Ordinal);
        return plans.GroupBy(p => (p.RepoId, p.Repo))
            .Select(g => new RepositoryStatus(g.Key.RepoId, g.Key.Repo,
                g.Count(p => p.Status == PlanStatus.Open),
                g.Count(p => p.Status == PlanStatus.InProgress),
                g.Count(p => p.Status == PlanStatus.Unknown),
                g.Count(p => stuck.Contains(p.Id)),
                g.Count(p => p.BlockedBy.Count > 0),
                g.Max(p => string.CompareOrdinal(p.LastNoteAt, p.UpdatedAt) > 0 ? p.LastNoteAt! : p.UpdatedAt)!,
                g.Where(p => p.Claim is { IsStale: false }).Select(p => p.Claim!.Actor).Distinct().ToList()))
            .OrderByDescending(r => r.Stuck + r.Blocked)
            .ThenByDescending(r => r.InProgress)
            .ThenByDescending(r => r.LastActivityAt, StringComparer.Ordinal)
            .ToList();
    }

    // Each kind is read newest first up to the limit, then they are merged.
    [SuppressMessage("Globalization", "CA1309:Use ordinal string comparison",
        Justification = "Translated to SQL, where text compares by bytes; an overload with StringComparison cannot be translated.")]
    private static List<Item> Items(PlanstashDbContext db, string? since, bool includeReadsAndFound, int limit)
    {
        var events = db.Events.Where(e => since == null || string.Compare(e.At, since) >= 0);
        if (!includeReadsAndFound) events = events.Where(e => e.FromStatus != null || e.Actor != "file");
        var items = events.OrderByDescending(e => e.At).Take(limit)
            .Select(e => new { e.At, e.Actor, e.PlanId, e.FromStatus, e.ToStatus, e.Note })
            .AsEnumerable()
            .Select(e => new Item(e.At, e.Actor,
                e.FromStatus is null && e.Actor == "file" ? ActivityKind.Found : ActivityKind.Status,
                e.PlanId, e.FromStatus, e.ToStatus, e.Note))
            .ToList();
        items.AddRange(db.Notes.Where(n => since == null || string.Compare(n.At, since) >= 0)
            .OrderByDescending(n => n.At).Take(limit)
            .Select(n => new Item(n.At, n.Actor, ActivityKind.Note, n.PlanId, null, n.Kind, n.Body)));
        items.AddRange(db.ClaimLog.Where(k => since == null || string.Compare(k.At, since) >= 0)
            .OrderByDescending(k => k.At).Take(limit)
            .Select(k => new Item(k.At, k.Actor, ActivityKind.Claim, k.PlanId, null, null, k.SessionLabel)));
        if (includeReadsAndFound)
            items.AddRange(db.Accesses.Where(a => since == null || string.Compare(a.At, since) >= 0)
                .OrderByDescending(a => a.At).Take(limit)
                .Select(a => new Item(a.At, a.Actor, ActivityKind.Read, a.PlanId, null, null, null)));
        return items.OrderByDescending(i => i.At, StringComparer.Ordinal).Take(limit).ToList();
    }

    private static List<ActivityEntry> Join(PlanstashDbContext db, List<Item> items)
    {
        // A client limited by a profile sees history only of the plans it may see.
        if (db.Scope.RepoIds is not null)
        {
            var inScope = PlanQueries.Scoped(db, db.Plans).Select(p => p.Id).ToHashSet();
            items = items.Where(i => inScope.Contains(i.PlanId)).ToList();
        }
        var ids = items.Select(i => i.PlanId).Distinct().ToList();
        var plans = db.Plans.Where(p => ids.Contains(p.Id))
            .Select(p => new
            {
                p.Id,
                p.Title,
                RepoId = p.Repo != null && p.Repo.Root.RemovedAt == null ? p.RepoId : null,
                Repo = p.Repo != null && p.Repo.Root.RemovedAt == null ? p.Repo.Name : null,
                IsHidden = p.Source == "file" && (p.Repo == null || p.Repo.Root.RemovedAt != null || p.Availability == "excluded"),
            })
            .ToDictionary(p => p.Id);
        return items.Select(i =>
        {
            var plan = plans[i.PlanId];
            return new ActivityEntry(i.At, i.Actor, i.Kind, PlanId.Format(i.PlanId), plan.Title, plan.RepoId, plan.Repo,
                i.From, i.To, i.Detail, plan.IsHidden);
        }).ToList();
    }

    // Started: a plan created by a person or agent, or reopened, or first given an open status.
    internal static bool IsOpening(ActivityEntry e) =>
        e.Kind == ActivityKind.Status
        && e.To is PlanStatus.Open or PlanStatus.InProgress
        && e.From is null or PlanStatus.Closed or PlanStatus.Cancelled or PlanStatus.Unknown;

    internal static bool IsClosing(ActivityEntry e) =>
        e.Kind == ActivityKind.Status && e.To == PlanStatus.Closed && e.From is not null;

    private List<StuckPlan> Stuck(List<PlanSummary> plans)
    {
        var limit = clock.GetUtcNow().UtcDateTime - StuckAfter;
        return plans
            .Where(p => p.Status is not (PlanStatus.Closed or PlanStatus.Cancelled))
            .Select(p => new StuckPlan(p,
                string.CompareOrdinal(p.LastNoteAt, p.UpdatedAt) > 0 ? p.LastNoteAt! : p.UpdatedAt,
                p.Claim?.IsStale == true))
            .Where(s => s.HasStaleClaim
                || s.Plan.Status == PlanStatus.InProgress && s.Plan.Claim is not { IsStale: false } && Time(s.LastActivityAt) < limit)
            .OrderBy(s => s.LastActivityAt, StringComparer.Ordinal)
            .ToList();
    }

    private static DateTime Time(string utc) => DateTime.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
