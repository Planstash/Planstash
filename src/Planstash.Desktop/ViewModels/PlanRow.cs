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

    /// <summary>Priority, being blocked, the group and the tags, in one line.</summary>
    public string? Details
    {
        get
        {
            var parts = new[]
            {
                Plan.Waiting ? $"● {Strings.WaitingForYou}" : null,
                Plan.Priority == PlanPriority.High ? $"↑ {Strings.High}" : null,
                Plan.BlockedBy.Count > 0 ? $"⛔ {Strings.Blocked}" : null,
                Plan.Group,
                Plan.Tags.Count == 0 ? null : string.Join(' ', Plan.Tags.Select(t => $"#{t}")),
            }.OfType<string>().ToList();
            return parts.Count == 0 ? null : string.Join("  ·  ", parts);
        }
    }

    /// <summary>How far the code has moved past the plan. Set for open and in-progress plans that name files.</summary>
    public PlanStaleness? Staleness { get; init; }

    /// <summary>Shown on a plan whose referenced files say the code has moved past it.</summary>
    public string? Outdated => Staleness is { MayBeOutdated: true } ? Strings.OutdatedBadge : null;

    public string? Warning => Plan.Availability switch
    {
        Availability.Missing => Strings.FileMissing,
        Availability.Unavailable => Strings.SourceUnavailable,
        _ => null,
    };
}
