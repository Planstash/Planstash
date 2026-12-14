namespace Planstash.Core.Models;

public sealed record PlanDetail(
    PlanSummary Plan, string? Markdown, IReadOnlyList<PlanEvent> History, IReadOnlyList<PlanAccess> Accesses,
    IReadOnlyList<PlanNote> Notes, PlanNote? LastHandoff,
    IReadOnlyList<RelatedPlan> Dependencies, IReadOnlyList<RelatedPlan> Dependents, IReadOnlyList<PlanQuestion> Questions,
    PlanVerify Verify);
