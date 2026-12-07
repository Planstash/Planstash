using System.Globalization;
using Microsoft.Data.Sqlite;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class ActivityService(SqliteDatabase db) : IActivityService
{
    private static readonly TimeSpan StuckAfter = TimeSpan.FromDays(7);

    // Every kind of record in one shape: at, actor, kind, plan, from, to, detail.
    private const string Feed = """
        SELECT at, actor, CASE WHEN from_status IS NULL AND actor = 'file' THEN 'found' ELSE 'status' END AS kind,
               plan_id, from_status, to_status, note AS detail FROM events
        UNION ALL SELECT at, actor, 'note', plan_id, NULL, kind, body FROM plan_notes
        UNION ALL SELECT at, actor, 'claim', plan_id, NULL, NULL, session_label FROM claim_log
        UNION ALL SELECT at, actor, 'read', plan_id, NULL, NULL, NULL FROM accesses
        """;

    public IReadOnlyList<ActivityEntry> Recent(bool includeReadsAndFound = false, int limit = 500)
    {
        using var c = db.Open();
        return Query(c, includeReadsAndFound ? "1 = 1" : "f.kind NOT IN ('read', 'found')", "LIMIT $limit",
            ("$limit", Math.Clamp(limit, 1, 5000)));
    }

    public ActivitySummary Summarize(int days)
    {
        days = Math.Clamp(days, 1, 366);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var periodStart = today.AddDays(1 - days);
        var seriesStart = today.AddDays(1 - Math.Max(days, 7));
        var since = seriesStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime()
            .ToString("O", CultureInfo.InvariantCulture);

        using var c = db.Open();
        var entries = Query(c, "f.kind NOT IN ('read', 'found') AND f.at >= $since", "", ("$since", since))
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

        var current = c.Query(PlanQueries.SelectPlans, PlanQueries.Map)
            .Where(p => p.Availability != Availability.Missing)
            .ToList();
        return new(inPeriod.Count(IsOpening), inPeriod.Count(IsClosing),
            current.Count(p => p.Status == PlanStatus.InProgress), Stuck(current), actors, daily);
    }

    // Started: a plan created by a person or agent, or reopened, or first given an open status.
    private static bool IsOpening(ActivityEntry e) =>
        e.Kind == ActivityKind.Status
        && e.To is PlanStatus.Open or PlanStatus.InProgress
        && e.From is null or PlanStatus.Closed or PlanStatus.Cancelled or PlanStatus.Unknown;

    private static bool IsClosing(ActivityEntry e) =>
        e.Kind == ActivityKind.Status && e.To == PlanStatus.Closed && e.From is not null;

    private static List<StuckPlan> Stuck(List<PlanSummary> plans)
    {
        var limit = DateTime.UtcNow - StuckAfter;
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

    private static List<ActivityEntry> Query(SqliteConnection c, string where, string tail, params (string, object?)[] args) =>
        c.Query($"""
            SELECT f.at, f.actor, f.kind, f.plan_id, p.title, r.id, r.name, f.from_status, f.to_status, f.detail,
                   p.source = 'file' AND (r.id IS NULL OR p.availability = 'excluded')
            FROM ({Feed}) f
            JOIN plans p ON p.id = f.plan_id
            LEFT JOIN {PlanQueries.ActiveRepos} r ON r.id = p.repo_id
            WHERE {where} ORDER BY f.at DESC {tail}
            """,
            r => new ActivityEntry(r.GetString(0), r.GetString(1), r.GetString(2), PlanId.Format(r.GetInt64(3)), r.GetString(4),
                r.Long(5), r.Text(6), r.Text(7), r.Text(8), r.Text(9), r.GetInt64(10) != 0),
            null, args);
}
