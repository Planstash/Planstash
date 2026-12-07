namespace Planstash.Core.Models;

/// <summary>A note one session leaves for the next.</summary>
public sealed record PlanNote(
    string At,
    string Actor,
    string? SessionLabel,
    string Kind,
    string Body,
    string? Branch,
    string? HeadCommit);
