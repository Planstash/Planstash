using Planstash.Core.Documents;

namespace Planstash.Core.Scanning;

/// <summary>A candidate seen on disk. Document and Text are null when the file was not read again.</summary>
internal sealed record FoundFile(string Path, string? Hash, long Size, long Mtime, PlanDocument? Document, string? Text = null);
