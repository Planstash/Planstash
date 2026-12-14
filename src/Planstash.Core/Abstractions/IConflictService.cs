using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>
/// Claims in one repository that work on the same files. Only claims the caller may see take part. Git answers are
/// cached until the next scan.
/// </summary>
public interface IConflictService
{
    /// <summary>The other claims that share files with this plan's claim. Empty when the plan is not claimed.</summary>
    IReadOnlyList<PlanConflict> ForPlan(string id);

    /// <summary>Every pair of claims in a repository that share files.</summary>
    IReadOnlyList<PlanOverlap> Overlaps();
}
