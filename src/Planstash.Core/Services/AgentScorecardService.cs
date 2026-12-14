using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Data;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

internal sealed class AgentScorecardService(CatalogDatabase database) : IAgentScorecard
{
    /// <summary>A record with a plan, a time and the name that wrote it.</summary>
    private sealed record Mark(long PlanId, string At, string Actor);

    private sealed record NoteMark(long PlanId, string At, string Actor, string Body);

    private sealed record Hold(long PlanId, string Actor, string ExpiresAt);

    [SuppressMessage("Globalization", "CA1309:Use ordinal string comparison",
        Justification = "Translated to SQL, where text compares by bytes; an overload with StringComparison cannot be translated.")]
    public IReadOnlyList<AgentScore> Scorecard(int days)
    {
        days = Math.Clamp(days, 1, 366);
        var since = DateOnly.FromDateTime(DateTime.Now).AddDays(1 - days)
            .ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime()
            .ToString("O", CultureInfo.InvariantCulture);

        using var db = database.Open();
        var closures = db.Events
            .Where(e => e.ToStatus == "closed" && e.FromStatus != null && string.Compare(e.At, since) >= 0)
            .Select(e => new Mark(e.PlanId, e.At, e.Actor))
            .AsEnumerable()
            .Where(m => IsAgent(m.Actor))
            .ToList();
        var claims = db.ClaimLog
            .Where(k => string.Compare(k.At, since) >= 0)
            .Select(k => new Mark(k.PlanId, k.At, k.Actor))
            .AsEnumerable()
            .Where(m => IsAgent(m.Actor))
            .ToList();
        var handoffs = db.Notes
            .Where(n => n.Kind == "handoff" && string.Compare(n.At, since) >= 0)
            .Select(n => new NoteMark(n.PlanId, n.At, n.Actor, n.Body))
            .AsEnumerable()
            .Where(n => IsAgent(n.Actor))
            .ToList();

        // Older history of the same plans: the claims before a closure, what came after it, and what was handed on.
        var plans = closures.Select(m => m.PlanId).Concat(claims.Select(m => m.PlanId)).Distinct().ToList();
        var log = db.ClaimLog.Where(k => plans.Contains(k.PlanId))
            .Select(k => new Mark(k.PlanId, k.At, k.Actor))
            .ToList()
            .GroupBy(m => m.PlanId)
            .ToDictionary(g => g.Key, g => g.OrderBy(m => m.At, StringComparer.Ordinal).ToList());
        var reopens = db.Events.Where(e => e.FromStatus == "closed" && plans.Contains(e.PlanId))
            .Select(e => new Mark(e.PlanId, e.At, e.Actor))
            .ToList()
            .GroupBy(m => m.PlanId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var released = db.Notes.Where(n => n.Kind == "handoff" && plans.Contains(n.PlanId))
            .Select(n => new NoteMark(n.PlanId, n.At, n.Actor, n.Body))
            .ToList()
            .GroupBy(n => n.PlanId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var holds = db.Claims.Where(c => plans.Contains(c.PlanId))
            .Select(c => new Hold(c.PlanId, c.Actor, c.ExpiresAt))
            .ToList()
            .ToDictionary(h => h.PlanId);

        var stale = claims.Where(claim => IsStale(claim, log, released, holds)).ToList();

        var names = closures.Select(m => m.Actor)
            .Concat(handoffs.Select(n => n.Actor))
            .Concat(claims.Select(m => m.Actor))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return names.Select(name =>
            {
                var mine = closures.Where(c => c.Actor == name).ToList();
                var written = handoffs.Where(n => n.Actor == name).ToList();
                return new AgentScore(name, mine.Count,
                    mine.Count(c => reopens.TryGetValue(c.PlanId, out var list) && list.Any(r => string.CompareOrdinal(r.At, c.At) > 0)),
                    written.Count,
                    written.Count(n => !HandoffNotes.IsComplete(n.Body)),
                    stale.Count(s => s.Actor == name),
                    Median(mine.Select(c => CycleTime(c, log)).OfType<TimeSpan>().ToList()));
            })
            .OrderByDescending(s => s.PlansClosed)
            .ThenByDescending(s => s.HandoffsReleased)
            .ThenBy(s => s.Agent, StringComparer.Ordinal)
            .ToList();
    }

    // The claim a closing name made most recently before it closed the plan.
    private static TimeSpan? CycleTime(Mark closure, Dictionary<long, List<Mark>> log)
    {
        if (!log.TryGetValue(closure.PlanId, out var entries)) return null;
        var start = entries.LastOrDefault(m => m.Actor == closure.Actor && string.CompareOrdinal(m.At, closure.At) <= 0);
        return start is null ? null : Parse(closure.At) - Parse(start.At);
    }

    // A claim went stale when it ended without a handoff from its holder, and it is not still held.
    // Ending means the next claim on the plan, or no claim at all (a release by the user, or a takeover).
    private static bool IsStale(
        Mark claim,
        Dictionary<long, List<Mark>> log,
        Dictionary<long, List<NoteMark>> released,
        Dictionary<long, Hold> holds)
    {
        var entries = log[claim.PlanId];
        var next = entries.ElementAtOrDefault(entries.IndexOf(claim) + 1);
        var handedOff = released.TryGetValue(claim.PlanId, out var notes) && notes.Any(n =>
            n.Actor == claim.Actor
            && string.CompareOrdinal(n.At, claim.At) >= 0
            && (next is null || string.CompareOrdinal(n.At, next.At) < 0));
        var stillHeld = next is null && holds.TryGetValue(claim.PlanId, out var hold)
            && hold.Actor == claim.Actor && !ClaimStore.IsExpired(hold.ExpiresAt);
        return !handedOff && !stillHeld;
    }

    private static bool IsAgent(string actor) => actor is not ("file" or "user");

    private static TimeSpan? Median(List<TimeSpan> values)
    {
        if (values.Count == 0) return null;
        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1
            ? values[middle]
            : TimeSpan.FromTicks((values[middle - 1].Ticks + values[middle].Ticks) / 2);
    }

    private static DateTimeOffset Parse(string utc) =>
        DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
