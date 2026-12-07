namespace Planstash.Core.Models;

/// <summary>A Markdown file seen before tracking. IsDefault says the default locations would pick it.</summary>
public sealed record FilePreview(string Path, string Title, string? Status, bool IsDefault);
