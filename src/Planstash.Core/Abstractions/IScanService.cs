using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Brings the catalog up to date with the disk. Never writes into a scanned folder.</summary>
public interface IScanService
{
    /// <summary>Tracks the folder, bringing back a removed one, and scans it.</summary>
    ScanReport Scan(string root, CancellationToken cancellation = default);

    /// <summary>Scans a folder only while it is tracked. For scans the user did not ask for.</summary>
    ScanReport Rescan(string root, CancellationToken cancellation = default);

    /// <summary>The repositories and Markdown files under a folder, with the saved rules. Writes nothing.</summary>
    IReadOnlyList<RepositoryPreview> Preview(string root, CancellationToken cancellation = default);

    /// <summary>
    /// Rescans roots whose last attempt is older than <paramref name="maxAge"/>, within a time budget.
    /// Returns true when some root could not be brought up to date.
    /// </summary>
    bool Refresh(TimeSpan maxAge, TimeSpan budget);
}
