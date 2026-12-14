namespace Planstash.Core.Models;

/// <summary>
/// What Git says about a claimed branch and worktree. Commits are newest first; the flags say a list was cut short.
/// </summary>
public sealed record ClaimGit(
    IReadOnlyList<GitCommit> Commits, bool CommitsTruncated, IReadOnlyList<ChangedFile> Files, bool FilesTruncated);
