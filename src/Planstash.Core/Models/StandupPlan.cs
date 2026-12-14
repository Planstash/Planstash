namespace Planstash.Core.Models;

/// <summary>
/// One plan in a standup. At is the moment the entry refers to (UTC, ISO 8601): when it closed, opened, was
/// claimed or last had activity. Owner is the client that closed, opened or holds it. StaleClaim is set when
/// its claim expired without a release.
/// </summary>
public sealed record StandupPlan(
    string Id,
    string Title,
    string? Owner,
    string? At,
    string? LastNote,
    bool StaleClaim,
    IReadOnlyList<string> BlockedBy);
