namespace Planstash.Core.Models;

/// <summary>
/// What one agent name did in a period, from its closures, claims and handoff notes. The name is self-reported.
/// </summary>
public sealed record AgentScore(
    string Agent,
    int PlansClosed,
    int ClosuresReopened,
    int HandoffsReleased,
    int ShortHandoffs,
    int StaleClaims,
    TimeSpan? MedianClaimToClose)
{
    /// <summary>Share of the plans closed in the period that were reopened later, or null when none were closed.</summary>
    public double? ReopenRate => PlansClosed == 0 ? null : (double)ClosuresReopened / PlansClosed;
}
