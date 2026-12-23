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
        string? group = null,
        string? priority = null,
        IReadOnlyCollection<string>? tags = null,
        bool archived = false,
        bool stale = false,
        bool waiting = false);

    /// <summary>Days a plan stays in the lists after it is closed or cancelled. Zero means it is never archived.</summary>
    int ArchiveAfterDays();

    void SetArchiveAfterDays(int days);

    /// <summary>
    /// Plans nobody holds and nothing blocks: open ones, and work in progress that was released or whose claim
    /// expired. High priority first, then handed over work, then what unblocks most, then the oldest.
    /// </summary>
    IReadOnlyList<ReadyPlan> ReadyPlans(long? repoId = null, int limit = 1);

    /// <summary>Every plan, archived ones included, in <see cref="PlanOrder"/> order. For the desktop list, which filters in memory.</summary>
    IReadOnlyList<PlanSummary> AllPlans();

    /// <summary>
    /// Ids of plans whose text contains <paramref name="query"/> (two characters or more). Files are read,
    /// never written.
    /// </summary>
    IReadOnlySet<string> SearchContent(string query, CompareInfo? compare = null);

    PlanDetail GetPlan(string id);

    /// <summary>
    /// How the text differs from what an agent last read, or from the previous version when no agent has read it.
    /// With <paramref name="actor"/>, only that agent's reads count. Null when there is nothing to show.
    /// </summary>
    PlanChanges? ChangesSinceRead(string id, string? actor = null);

    /// <summary>
    /// Files a lost plan could now be: plans of the same repository found on disk that nobody has worked with.
    /// Empty unless the plan's file is missing.
    /// </summary>
    IReadOnlyList<PlanSummary> RelinkCandidates(string id);

    /// <summary>
    /// Says the lost plan <paramref name="id"/> is the file of <paramref name="foundId"/>. The lost plan keeps
    /// its id, history and notes; the newly found record goes away.
    /// </summary>
    PlanSummary Relink(string id, string foundId, string actor = "user");

    PlanSummary SavePlan(string title, string markdown, long? repoId = null, string? requestId = null, string actor = "user");

    /// <summary>
    /// <see cref="SavePlan"/> that also reports open plans which resemble the new one. With
    /// <paramref name="rejectSimilar"/> nothing is saved when some do, and the error lists them. A retry with a
    /// known <paramref name="requestId"/> returns the earlier plan and is never refused.
    /// </summary>
    PlanSaveResult SavePlanWithSimilar(
        string title, string markdown, long? repoId, string? requestId, string actor, bool rejectSimilar);

    /// <summary>
    /// Open plans whose title and text resemble the given ones: in the repository, or in every repository when
    /// <paramref name="repoId"/> is null. Best first, at most three. Local only; writes nothing.
    /// </summary>
    IReadOnlyList<SimilarPlan> FindSimilar(string title, string markdown, long? repoId = null);

    /// <summary>
    /// Replaces the text, and optionally the title, of a plan saved in Planstash; file plans are edited in
    /// their file. The revision rises, so two writers cannot silently overwrite each other.
    /// </summary>
    PlanSummary UpdatePlan(
        string id, string markdown, long expectedRevision, string? title = null, string actor = "user", string? claimToken = null);

    /// <summary>
    /// An agent cannot change a plan another session holds without that claim's token. Closing or cancelling
    /// ends the claim.
    /// </summary>
    PlanSummary SetStatus(
        string id, string status, long expectedRevision, string? note = null, string actor = "user", string? claimToken = null);

    /// <summary>Drops the local choice of a file plan so that the file's own status applies again.</summary>
    PlanSummary UseSourceStatus(string id, string actor = "user");

    /// <summary>
    /// Removes a plan saved in Planstash, or a file plan whose file is gone, with its history. A plan whose file
    /// exists would be found again, so it is refused, and so is one a session holds. For the user only: no agent
    /// tool calls this.
    /// </summary>
    void DeletePlan(string id);

    /// <summary>The full path of a file plan that can be safely opened, or null.</summary>
    string? SourceFile(string id);
}
