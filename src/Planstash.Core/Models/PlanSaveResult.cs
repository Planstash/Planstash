namespace Planstash.Core.Models;

/// <summary>The saved plan, and the open plans that look like it. Similar is empty when nothing resembles it.</summary>
public sealed record PlanSaveResult(PlanSummary Plan, IReadOnlyList<SimilarPlan> Similar);
