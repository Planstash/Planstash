using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Brings the catalog up to date with the disk. Never writes into a scanned folder.</summary>
public interface IScanService
{
    ScanReport Scan(string root, CancellationToken cancellation = default);

    ScanReport Rescan(string root, CancellationToken cancellation = default);

    /// <summary>The repositories and Markdown files under a folder, with the saved rules. Writes nothing.</summary>
    IReadOnlyList<RepositoryPreview> Preview(string root, CancellationToken cancellation = default);

    /// <summary>
    /// Rescans roots whose last attempt is older than <paramref name="maxAge"/>, within a time budget.
    /// Returns true when some root could not be brought up to date.
    /// </summary>
    bool Refresh(TimeSpan maxAge, TimeSpan budget);
}
