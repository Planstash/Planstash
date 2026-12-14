namespace Planstash.Core.Models;

/// <summary>The newest commit of a claimed plan. IsQuiet marks a claim with no commit for two days.</summary>
public sealed record ClaimCommit(DateTimeOffset CommittedAt, bool IsQuiet);
