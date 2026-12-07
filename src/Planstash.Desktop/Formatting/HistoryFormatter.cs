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
        var client = actor.StartsWith("mcp:", StringComparison.Ordinal) ? actor[4..] : actor;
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

    public static string Date(string utc) =>
        DateTime.Parse(utc, null, DateTimeStyles.RoundtripKind).ToLocalTime().ToString("d MMM yyyy HH:mm", Strings.Culture);
}
