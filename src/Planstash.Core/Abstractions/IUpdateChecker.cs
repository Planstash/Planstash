using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Asks GitHub whether a newer release exists. Nothing is downloaded.</summary>
public interface IUpdateChecker
{
    /// <summary>
    /// The newer release, or null when there is none or it cannot be asked (offline, rate limit, no public
    /// releases). Never throws for those.
    /// </summary>
    Task<UpdateInfo?> CheckAsync(bool includePrereleases, CancellationToken cancellation = default);
}
