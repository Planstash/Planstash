namespace Planstash.Core.Models;

/// <summary>
/// Where one repository stands. RepoId is null for plans saved without a repository. Holders are the
/// clients with a live claim.
/// </summary>
public sealed record RepositoryStatus(
    long? RepoId, string? Repo, int Open, int InProgress, int Unknown, int Stuck, int Blocked, string LastActivityAt,
    IReadOnlyList<string> Holders);
