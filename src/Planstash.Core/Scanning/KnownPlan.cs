namespace Planstash.Core.Scanning;

/// <summary>What the catalog already holds for a file plan.</summary>
internal sealed record KnownPlan(long Id, string Path, string? Hash, long? Size, long? Mtime, string Title,
    string? FileStatus, string? LocalStatus, string? Snapshot, string Availability);
