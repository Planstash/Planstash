using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>The standup: what was finished, started, is in progress, stuck or blocked. Read only.</summary>
public interface IStandupService
{
    /// <summary>
    /// Activity since <paramref name="since"/>, and the state now, grouped by repository. With
    /// <paramref name="repoId"/>, only that repository. Plans of removed folders are left out.
    /// </summary>
    StandupReport Report(DateTimeOffset since, long? repoId = null);
}
