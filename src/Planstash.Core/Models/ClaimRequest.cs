namespace Planstash.Core.Models;

/// <summary>What a session says about itself when it takes a plan. Branch and commit are self-reported.</summary>
public sealed record ClaimRequest(
    string SessionLabel,
    string? Branch = null,
    string? Worktree = null,
    string? HeadCommit = null,
    int TtlMinutes = 120,
    bool Takeover = false,
    string? Token = null,
    bool Resume = false);
