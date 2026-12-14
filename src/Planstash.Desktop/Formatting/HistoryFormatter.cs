using System.Globalization;
using Planstash.Core.Models;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Formatting;

public static class HistoryFormatter
{
    /// <summary>Client names are self-reported by each agent.</summary>
    public static string Actor(string actor)
    {
        if (actor == "user") return Strings.You;
        if (actor == "file") return Strings.File;
        if (!actor.StartsWith("mcp:", StringComparison.Ordinal)) return Client(actor);
        return actor[4..].Split('/', 2) is [var profile, var client]
            ? $"{Client(client)} ({profile})"
            : Client(actor[4..]);
    }

    private static string Client(string client)
    {
        if (client.Contains("codex", StringComparison.OrdinalIgnoreCase)) return "Codex";
        if (client.Contains("claude", StringComparison.OrdinalIgnoreCase)
            || client.StartsWith("local-agent-mode", StringComparison.OrdinalIgnoreCase)) return "Claude";
        return client;
    }

    public static LogLine Event(PlanEvent e)
    {
        var who = Actor(e.Actor);
        var what = e.From is null ? Localizer.Format(Strings.Added, who, Localizer.Status(e.To))
            : e.To == PlanStatus.Closed ? Localizer.Format(Strings.ClosedBy, who)
            : e.To == PlanStatus.Cancelled ? Localizer.Format(Strings.CancelledBy, who)
            : e.From is PlanStatus.Closed or PlanStatus.Cancelled ? Localizer.Format(Strings.Reopened, who, Localizer.Status(e.To))
            : Localizer.Format(Strings.Changed, who, Localizer.Status(e.From), Localizer.Status(e.To));
        return new(Date(e.At), what + (e.Note is null ? "" : $": {e.Note}"));
    }

    public static LogLine Note(PlanNote note)
    {
        var kind = note.Kind switch
        {
            NoteKind.Progress => Strings.NoteProgress,
            NoteKind.Decision => Strings.NoteDecision,
            NoteKind.Takeover => Strings.NoteTakeover,
            NoteKind.Change => Strings.NoteChange,
            _ => Strings.NoteHandoff,
        };
        var where = string.Join(" @ ", new[] { note.Branch, note.HeadCommit }.Where(v => !string.IsNullOrWhiteSpace(v)));
        return new(Date(note.At), $"{Actor(note.Actor)} · {kind}{(where.Length == 0 ? "" : $" · {where}")}\n{note.Body}");
    }

    public static string Claim(PlanClaim claim)
    {
        var what = string.IsNullOrWhiteSpace(claim.Branch) ? claim.SessionLabel : $"{claim.SessionLabel} ({claim.Branch})";
        var until = DateTime.Parse(claim.ExpiresAt, null, DateTimeStyles.RoundtripKind).ToLocalTime().ToString("HH:mm", Strings.Culture);
        return Localizer.Format(claim.IsStale ? Strings.ClaimStale : Strings.ClaimActive, Actor(claim.Actor), what, until);
    }

    public static string Conflict(PlanConflict conflict)
    {
        var more = conflict.SharedCount > conflict.SharedFiles.Count
            ? ", " + Localizer.Format(Strings.ConflictMore, conflict.SharedCount - conflict.SharedFiles.Count)
            : "";
        return Localizer.Format(Strings.ConflictLine, conflict.PlanId, Actor(conflict.Owner), string.Join(", ", conflict.SharedFiles) + more);
    }

    public static string Commit(ClaimCommit commit) => Localizer.Format(commit.IsQuiet ? Strings.ClaimQuiet : Strings.LastCommit,
        commit.CommittedAt.ToLocalTime().ToString("d MMM yyyy HH:mm", Strings.Culture));

    public static string Date(string utc) => Local(utc, "d MMM yyyy HH:mm");

    public static string Day(string utc) => Local(utc, "dddd, d MMMM");

    public static string Time(string utc) => Local(utc, "HH:mm");

    private static string Local(string utc, string format) =>
        DateTime.Parse(utc, null, DateTimeStyles.RoundtripKind).ToLocalTime().ToString(format, Strings.Culture);
}
