using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>What happened, for the overview and the audit list.</summary>
public interface IActivityService
{
    /// <summary>
    /// Newest first, including plans of removed folders. Reads and first sightings of files are left out
    /// unless asked for. With <paramref name="since"/>, only what happened at or after it.
    /// </summary>
    IReadOnlyList<ActivityEntry> Recent(bool includeReadsAndFound = false, int limit = 500, DateTimeOffset? since = null);

    /// <summary>
    /// Counts for today and the previous <paramref name="days"/> - 1 days in local time. The daily series
    /// covers at least a week so there is something to compare with.
    /// </summary>
    ActivitySummary Summarize(int days);

    /// <summary>Every repository with plans, the ones needing attention first.</summary>
    IReadOnlyList<RepositoryStatus> Repositories();
}
