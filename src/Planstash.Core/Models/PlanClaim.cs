namespace Planstash.Core.Models;

/// <summary>Who is working on a plan right now. The token that proves ownership is never part of it.</summary>
public sealed record PlanClaim(
    string Actor,
    string SessionLabel,
    string? Branch,
    string? Worktree,
    string? HeadCommit,
    string ClaimedAt,
    string ExpiresAt,
    bool IsStale);
