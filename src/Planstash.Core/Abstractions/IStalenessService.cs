using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Says how far the code has moved past plans. Read-only: nothing is written into a repository.</summary>
public interface IStalenessService
{
    /// <summary>
    /// The staleness of the open and in-progress plans among <paramref name="plans"/> that name repository paths,
    /// keyed by plan id. Other plans, and plans that name no path, are absent. Git is only read, in each plan's own
    /// repository, for the checked-out branch.
    /// </summary>
    IReadOnlyDictionary<string, PlanStaleness> ForPlans(IEnumerable<PlanSummary> plans);
}
