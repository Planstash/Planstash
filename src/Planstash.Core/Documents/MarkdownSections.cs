using System.Text.RegularExpressions;
using Planstash.Core.Models;

namespace Planstash.Core.Documents;

/// <summary>Finds the sections of a Markdown plan by their headings. Lines inside code fences are not headings.</summary>
internal static partial class MarkdownSections
{
    /// <summary>Every section that starts at a heading of exactly <paramref name="level"/>.</summary>
    public static IReadOnlyList<MarkdownSection> AtLevel(string markdown, int level)
    {
        var lines = markdown.Split('\n');
        var headings = Headings(lines);
        return headings.Where(h => h.Level == level).Select(h => Section(lines, headings, h)).ToList();
    }

    /// <summary>Every section whose heading text equals <paramref name="heading"/>, ignoring case and any leading '#'.</summary>
    public static IReadOnlyList<MarkdownSection> Named(string markdown, string heading)
    {
        var wanted = heading.Trim().TrimStart('#').Trim();
        var lines = markdown.Split('\n');
        var headings = Headings(lines);
        return headings.Where(h => string.Equals(h.Text, wanted, StringComparison.OrdinalIgnoreCase))
            .Select(h => Section(lines, headings, h))
            .ToList();
    }

    private static MarkdownSection Section(string[] lines, List<Heading> headings, Heading start)
    {
        var end = headings.Where(h => h.Index > start.Index && h.Level <= start.Level)
            .Select(h => h.Index)
            .DefaultIfEmpty(lines.Length)
            .First();
        return new(start.Text, start.Level, string.Join('\n', lines[start.Index..end]).TrimEnd());
    }

    private static List<Heading> Headings(string[] lines)
    {
        var found = new List<Heading>();
        string? fence = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var marker = Fence().Match(line);
            if (fence is not null)
            {
                // A closing fence repeats the opening character at least as often, and nothing else.
                var trimmed = line.Trim();
                if (trimmed.Length >= fence.Length && trimmed.All(c => c == fence[0])) fence = null;
                continue;
            }
            if (marker.Success)
            {
                fence = marker.Groups[1].Value;
                continue;
            }
            if (HeadingLine().Match(line) is { Success: true } match)
                found.Add(new(i, match.Groups[1].Length, TrailingHashes().Replace(match.Groups[2].Value, "")));
        }
        return found;
    }

    [GeneratedRegex(@"^ {0,3}(`{3,}|~{3,})")]
    private static partial Regex Fence();

    [GeneratedRegex(@"^ {0,3}(#{1,6})[ \t]+(\S.*?)[ \t]*$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"[ \t]+#+$")]
    private static partial Regex TrailingHashes();

    private readonly record struct Heading(int Index, int Level, string Text);
}
