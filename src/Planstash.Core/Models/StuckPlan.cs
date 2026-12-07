namespace Planstash.Core.Models;

/// <summary>Started work that seems to have stopped.</summary>
public sealed record StuckPlan(PlanSummary Plan, string LastActivityAt, bool HasStaleClaim);
