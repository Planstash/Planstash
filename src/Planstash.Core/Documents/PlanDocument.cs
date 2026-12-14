using System.Text.RegularExpressions;
using Planstash.Core.Models;

namespace Planstash.Core.Documents;

/// <summary>
/// What is read from a Markdown plan: title, status, the verify command and checklist progress. Only top-level
/// front matter keys count.
/// </summary>
public sealed partial record PlanDocument(string Title, string? Status, int TasksDone, int TasksTotal, string? Verify = null)
{
    [GeneratedRegex(@"^\s*(?:[-*+]|\d+[.)])\s+\[([ xX])\](?:\s|$)")]
    private static partial Regex Task();

    public static PlanDocument Parse(string markdown, string fallbackTitle)
    {
        var lines = markdown.TrimStart('﻿').ReplaceLineEndings("\n").Split('\n');
        string? title = null, status = null, verify = null;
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
                    else if (line.StartsWith("verify:", StringComparison.Ordinal)) verify = Scalar(line[7..]);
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

        var (done, total) = (0, 0);
        var code = false;
        foreach (var line in lines[body..])
        {
            var text = line.TrimStart();
            if (text.StartsWith("```", StringComparison.Ordinal) || text.StartsWith("~~~", StringComparison.Ordinal))
            {
                code = !code;
            }
            else if (!code && Task().Match(line) is { Success: true } task)
            {
                total++;
                if (task.Groups[1].Value != " ") done++;
            }
        }

        return new(string.IsNullOrWhiteSpace(title) ? fallbackTitle : title, PlanStatus.FromSource(status), done, total,
            string.IsNullOrWhiteSpace(verify) ? null : verify);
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
