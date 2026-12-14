namespace Planstash.Core.Models;

/// <summary>The order of every plan list: unfinished high priority plans first, then the newest.</summary>
public static class PlanOrder
{
    public static int Rank(PlanSummary plan) =>
        plan.Priority == PlanPriority.High && plan.Status is not (PlanStatus.Closed or PlanStatus.Cancelled) ? 1 : 0;
}
