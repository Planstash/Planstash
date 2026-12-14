using Planstash.Core.Data.Entities;

namespace Planstash.Core.Scanning;

/// <summary>What the catalog already holds for a file plan.</summary>
internal sealed record KnownPlan(long Id, string Path, string? Hash, long? Size, long? Mtime, string Title,
    string? FileStatus, string? LocalStatus, string? Snapshot, string Availability, bool HasVersion)
{
    public static KnownPlan From(PlanEntity p, bool hasVersion) => new(p.Id, p.RelPath!, p.ContentHash, p.Size, p.Mtime, p.Title,
        p.FileStatus, p.LocalStatus, p.LocalSnapshot, p.Availability, hasVersion);
}
