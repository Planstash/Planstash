using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Cli.Tui;

/// <summary>What the terminal screen shows and does, without any terminal code.</summary>
internal sealed class TuiModel(IPlanService plans)
{
    private static readonly string?[] Filters =
        [null, PlanStatus.Open, PlanStatus.InProgress, PlanStatus.Closed, PlanStatus.Cancelled, PlanStatus.Unknown];

    private int _filter;

    public string Search { get; set; } = "";

    public string? Filter => Filters[_filter];

    public IReadOnlyList<PlanSummary> Plans { get; private set; } = [];

    public string Message { get; private set; } = "";

    public IReadOnlyList<string> Rows => Plans
        .Select(p => $"{p.Id,-7} {p.Status,-11} {Cut(p.Repo ?? "-", 14),-14} {p.Title}")
        .ToList();

    public string Title => $"Planstash · {Filter ?? "all"} · {Plans.Count}";

    public void Reload()
    {
        var inText = plans.SearchContent(Search);
        Plans = plans.AllPlans()
            .Where(p => p.Availability != Availability.Missing
                && (Filter is null || p.Status == Filter)
                && (Search.Trim().Length == 0 || inText.Contains(p.Id)
                    || new[] { p.Id, p.Title, p.Repo, p.Path }.Any(f =>
                        f?.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) == true)))
            .ToList();
    }

    public void NextFilter()
    {
        _filter = (_filter + 1) % Filters.Length;
        Reload();
    }

    public string Detail(int index)
    {
        if (index < 0 || index >= Plans.Count) return "";
        try
        {
            var detail = plans.GetPlan(Plans[index].Id);
            var plan = detail.Plan;
            var lines = new List<string>
            {
                string.Join("  ·  ", new[] { plan.Id, plan.Status, plan.Repo, plan.Path }.OfType<string>()),
            };
            if (plan.Claim is { } claim)
                lines.Add($"{(claim.IsStale ? "Stale claim" : "Held")}: {claim.SessionLabel} ({claim.Actor})");
            if (plan.BlockedBy.Count > 0) lines.Add($"Blocked by {string.Join(", ", plan.BlockedBy)}");
            if (detail.LastHandoff is { } handoff) lines.Add($"Last handoff: {handoff.Body}");
            lines.Add("---");
            lines.Add(detail.Markdown ?? "(the file cannot be read)");
            lines.Add("---");
            lines.Add(string.Join('\n', detail.History.Select(e => string.Create(CultureInfo.InvariantCulture,
                $"- {DateTime.Parse(e.At, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToLocalTime():yyyy-MM-dd HH:mm}  {e.From ?? "new"} to {e.To}, {e.Actor}"))));
            // The panel renders Markdown, where a single newline would join lines.
            return string.Join("\n\n", lines);
        }
        catch (PlanstashException e)
        {
            return e.Message;
        }
    }

    public void SetStatus(int index, string status)
    {
        if (index < 0 || index >= Plans.Count) return;
        var plan = Plans[index];
        try
        {
            plans.SetStatus(plan.Id, status, plan.Revision);
            Message = $"{plan.Id}: {status}";
        }
        catch (PlanstashException e)
        {
            Message = e.Message;
        }
        Reload();
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";
}
