using Planstash.Core.Models;

namespace Planstash.Core.Documents;

/// <summary>Title and status read from a Markdown plan. Only top-level front matter keys are read.</summary>
public sealed record PlanDocument(string Title, string? Status)
{
    public static PlanDocument Parse(string markdown, string fallbackTitle)
    {
        var lines = markdown.TrimStart('﻿').ReplaceLineEndings("\n").Split('\n');
        string? title = null, status = null;
        var body = 0;

        if (lines[0].TrimEnd() == "---")
        {
            var end = Array.FindIndex(lines, 1, l => l.TrimEnd() is "---" or "...");
            if (end > 0)
            {
                foreach (var line in lines[1..end])
                {
                    if (line.StartsWith("title:", StringComparison.Ordinal)) title = Scalar(line[6..]);
                    else if (line.StartsWith("status:", StringComparison.Ordinal)) status = Scalar(line[7..]);
                }
                body = end + 1;
            }
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            var fenced = false;
            foreach (var line in lines[body..])
            {
                if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
                    fenced = !fenced;
                else if (!fenced && line.StartsWith("# ", StringComparison.Ordinal))
                {
                    title = line[2..].Trim();
                    break;
                }
            }
        }

        return new(string.IsNullOrWhiteSpace(title) ? fallbackTitle : title, PlanStatus.FromSource(status));
    }

    private static string Scalar(string raw)
    {
        var value = raw.Trim();
        if (value.Length > 1 && value[0] is '"' or '\'')
        {
            var close = value.IndexOf(value[0], 1);
            if (close > 0) return value[1..close];
        }
        var comment = value.IndexOf(" #", StringComparison.Ordinal);
        return comment < 0 ? value : value[..comment].TrimEnd();
    }
}
