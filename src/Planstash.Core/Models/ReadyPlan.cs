namespace Planstash.Core.Models;

/// <summary>A plan that can be started now.</summary>
/// <param name="HandedOver">Work on it began and was left, so it continues rather than starts.</param>
/// <param name="Unblocks">Unfinished plans that wait for this one.</param>
public sealed record ReadyPlan(PlanSummary Plan, bool HandedOver, int Unblocks);
