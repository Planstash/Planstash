using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Tracked folders and the repositories found in them.</summary>
public interface IRepositoryService
{
    IReadOnlyList<RepositoryInfo> ListRepositories(string? query = null);

    /// <summary>
    /// The tracked repository containing <paramref name="path"/>, the innermost one if nested. A folder in a Git
    /// worktree resolves to its main working copy.
    /// </summary>
    RepositoryInfo FindRepository(string path);

    IReadOnlyList<string> Roots();

    /// <summary>
    /// Stops tracking a folder. Nothing on disk changes. Its file plans leave the catalog with their history;
    /// plans saved in Planstash are kept without a repository.
    /// </summary>
    void RemoveRoot(string path);

    string? LastScanAt();

    IReadOnlyList<string> ScanErrors();

    /// <summary>Grows with every write by any process; lets an open window notice changes.</summary>
    long ChangeSequence();
}
