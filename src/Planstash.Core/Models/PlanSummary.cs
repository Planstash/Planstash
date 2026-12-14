namespace Planstash.Core.Models;

public sealed record PlanSummary(
    string Id,
    string Title,
    long? RepoId,
    string? Repo,
    string Status,
    string? SourceStatus,
    string Source,
    string? Path,
    string Availability,
    long Revision,
    string UpdatedAt,
    PlanClaim? Claim,
    string? LastNoteAt,
    int TasksDone,
    int TasksTotal,
    string Priority,
    string? Group,
    IReadOnlyList<string> BlockedBy,
    IReadOnlyList<string> Tags);
