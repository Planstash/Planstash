using Planstash.Core.Documents;

namespace Planstash.Core.Scanning;

/// <summary>A candidate seen on disk. Document is null when the file did not change.</summary>
internal sealed record FoundFile(string Path, string? Hash, long Size, long Mtime, PlanDocument? Document);
