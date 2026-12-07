using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Reads and changes plans.</summary>
public interface IPlanService
{
    PlanPage ListPlans(
        long? repoId = null,
        IReadOnlyCollection<string>? statuses = null,
        string? query = null,
        int limit = 25,
        string? cursor = null,
        bool includeMissing = false);

    /// <summary>Every plan, newest id first. For the desktop list, which filters in memory.</summary>
    IReadOnlyList<PlanSummary> AllPlans();

    PlanDetail GetPlan(string id);

    PlanSummary SavePlan(string title, string markdown, long? repoId = null, string? requestId = null, string actor = "user");

    PlanSummary SetStatus(string id, string status, long expectedRevision, string? note = null, string actor = "user");

    /// <summary>Drops the local choice of a file plan so that the file's own status applies again.</summary>
    PlanSummary UseSourceStatus(string id, string actor = "user");

    /// <summary>The full path of a file plan that can be safely opened, or null.</summary>
    string? SourceFile(string id);
}
