namespace Planstash.Core.Models;

/// <summary>A path that differs from HEAD in a worktree, as git status short codes name it (e.g. M, A, D, ??).</summary>
public sealed record ChangedFile(string Status, string Path);
