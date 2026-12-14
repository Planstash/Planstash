namespace Planstash.Core.Models;

/// <summary>One repository's part of a standup. RepoId and Repo are null for plans saved without a repository.</summary>
public sealed record StandupRepository(
    long? RepoId,
    string? Repo,
    IReadOnlyList<StandupPlan> Closed,
    IReadOnlyList<StandupPlan> Opened,
    IReadOnlyList<StandupPlan> InProgress,
    IReadOnlyList<StandupPlan> Stuck,
    IReadOnlyList<StandupPlan> Blocked);
