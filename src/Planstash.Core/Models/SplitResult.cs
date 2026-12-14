namespace Planstash.Core.Models;

/// <summary>The source plan after a split, and the plans made from its parts, in the order of the parts.</summary>
public sealed record SplitResult(PlanSummary Plan, IReadOnlyList<PlanSummary> Children);
