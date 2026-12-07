namespace Planstash.Core.Models;

public sealed record PlanPage(IReadOnlyList<PlanSummary> Plans, int Total, string? NextCursor);
