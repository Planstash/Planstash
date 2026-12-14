namespace Planstash.Core.Models;

/// <summary>A commit on a claimed branch: its short hash, committer time and subject.</summary>
public sealed record GitCommit(string Hash, DateTimeOffset CommittedAt, string Subject);
