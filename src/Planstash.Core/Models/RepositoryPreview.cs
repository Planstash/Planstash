namespace Planstash.Core.Models;

/// <summary>A repository as it would be tracked. IsLinked marks a Git worktree or submodule.</summary>
public sealed record RepositoryPreview(
    string Path, string Name, string RelativePath, bool IsLinked, RepoRules Rules, IReadOnlyList<FilePreview> Files);
