using System.Globalization;
using System.Text;
using Planstash.Core.Models;

namespace Planstash.Core.Services;

/// <summary>The standup as Markdown, for the command line, the MCP tool and the clipboard.</summary>
public static class StandupFormatter
{
    private const int NoteLength = 160;

    public static string Markdown(StandupReport report)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"# Standup since {Local(report.Since)}");
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"Generated {Local(report.GeneratedAt)}. Times are local.");
        if (report.Repositories.Count == 0)
        {
            text.AppendLine();
            text.AppendLine("Nothing to report.");
            return text.ToString();
        }
        foreach (var repository in report.Repositories)
        {
            text.AppendLine();
            text.AppendLine(CultureInfo.InvariantCulture, $"## {repository.Repo ?? "Plans outside a repository"}");
            Section(text, "Closed", repository.Closed, p => $"by {p.Owner ?? "unknown"}, {Local(p.At)}");
            Section(text, "Opened", repository.Opened, p => $"by {p.Owner ?? "unknown"}, {Local(p.At)}");
            Section(text, "In progress", repository.InProgress, p => p.Owner is null
                ? "not held"
                : $"held by {p.Owner}, claimed {Local(p.At)}", withNote: true);
            Section(text, "Stuck", repository.Stuck, p => (p.Owner is null ? "" : $"held by {p.Owner}, ")
                + (p.StaleClaim ? "claim expired" : "no claim")
                + $", last activity {Local(p.At)}", withNote: true);
            Section(text, "Blocked", repository.Blocked, p => $"waits for {string.Join(", ", p.BlockedBy)}");
        }
        return text.ToString();
    }

    private static void Section(StringBuilder text, string heading, IReadOnlyList<StandupPlan> plans,
        Func<StandupPlan, string> detail, bool withNote = false)
    {
        if (plans.Count == 0) return;
        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"### {heading}");
        foreach (var plan in plans)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- {plan.Id} {plan.Title} ({detail(plan)})");
            if (withNote && plan.LastNote is { Length: > 0 } note)
                text.AppendLine(CultureInfo.InvariantCulture, $"  Last note: {OneLine(note)}");
        }
    }

    private static string OneLine(string note)
    {
        var line = string.Join(" ", note.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= NoteLength ? line : string.Concat(line.AsSpan(0, NoteLength - 1), "…");
    }

    private static string Local(string? utc) =>
        utc is null
            ? "-"
            : DateTime.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                .ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
