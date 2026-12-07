using System.Globalization;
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
        bool includeMissing = false,
        string? group = null);

    /// <summary>Every plan, newest id first. For the desktop list, which filters in memory.</summary>
    IReadOnlyList<PlanSummary> AllPlans();

    /// <summary>
    /// Ids of plans whose text contains <paramref name="query"/> (two characters or more). Files are read,
    /// never written.
    /// </summary>
    IReadOnlySet<string> SearchContent(string query, CompareInfo? compare = null);

    PlanDetail GetPlan(string id);

    PlanSummary SavePlan(string title, string markdown, long? repoId = null, string? requestId = null, string actor = "user");

    /// <summary>
    /// An agent cannot change a plan another session holds without that claim's token. Closing or cancelling
    /// ends the claim.
    /// </summary>
    PlanSummary SetStatus(
        string id, string status, long expectedRevision, string? note = null, string actor = "user", string? claimToken = null);

    /// <summary>Drops the local choice of a file plan so that the file's own status applies again.</summary>
    PlanSummary UseSourceStatus(string id, string actor = "user");

    /// <summary>The full path of a file plan that can be safely opened, or null.</summary>
    string? SourceFile(string id);
}
