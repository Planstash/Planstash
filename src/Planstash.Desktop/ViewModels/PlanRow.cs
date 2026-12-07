using System.Globalization;
using Planstash.Core.Models;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed record PlanRow(PlanSummary Plan)
{
    public string Title => Plan.Title;
    public string Id => Plan.Id;
    public string StatusValue => Plan.Status;
    public string Status => Localizer.Status(Plan.Status);
    public string Repository => Plan.Repo ?? Strings.NoRepository;
    public string Date => DateTime.Parse(Plan.UpdatedAt, null, DateTimeStyles.RoundtripKind).ToLocalTime().ToString("d MMM", Strings.Culture);

    /// <summary>Who holds the plan, for the list.</summary>
    public string? Claim => Plan.Claim is { } claim
        ? Localizer.Format(claim.IsStale ? Strings.ClaimBadgeStale : Strings.ClaimBadge, HistoryFormatter.Actor(claim.Actor))
        : null;

    /// <summary>Checklist progress, for plans that have one.</summary>
    public string? Progress => Plan.TasksTotal > 0 ? $"{Plan.TasksDone}/{Plan.TasksTotal}" : null;

    public string? Warning => Plan.Availability switch
    {
        Availability.Missing => Strings.FileMissing,
        Availability.Unavailable => Strings.SourceUnavailable,
        _ => null,
    };
}
