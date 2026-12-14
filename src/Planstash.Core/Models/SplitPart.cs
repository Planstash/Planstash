namespace Planstash.Core.Models;

/// <summary>
/// One child plan of a split: its own <see cref="Markdown"/>, or the section under <see cref="Heading"/> of the source.
/// Exactly one of the two is given.
/// </summary>
public sealed record SplitPart(string Title, string? Markdown = null, string? Heading = null);
