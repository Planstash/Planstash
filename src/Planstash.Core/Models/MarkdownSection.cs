namespace Planstash.Core.Models;

/// <summary>A part of a plan's text that starts at a heading and runs up to the next heading of the same or a higher level.</summary>
public sealed record MarkdownSection(string Title, int Level, string Markdown);
