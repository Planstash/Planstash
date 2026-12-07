using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Copies of the catalog database. Repository files and window preferences are not included.</summary>
public interface IBackupService
{
    string Folder { get; }

    /// <summary>
    /// A consistent, verified copy. With <paramref name="targetPath"/> the copy goes there instead of the
    /// backup folder; the target must not exist or be inside a tracked folder.
    /// </summary>
    BackupInfo Create(string? targetPath = null);

    /// <summary>Newest first.</summary>
    IReadOnlyList<BackupInfo> List();

    /// <summary>
    /// Makes a daily copy if the last one is older than a day, then forgets reads older than 90 days.
    /// Never throws; meant for startup.
    /// </summary>
    void TryCreateDaily();

    /// <summary>
    /// Replaces the catalog's content with a backup, given by name or path. The current content is backed up
    /// first. Claims are dropped, because the sessions that held them are not part of the past being restored.
    /// </summary>
    void Restore(string nameOrPath);
}
