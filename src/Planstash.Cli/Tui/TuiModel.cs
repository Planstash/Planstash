using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Cli.Tui;

/// <summary>What the terminal screen shows and does, without any terminal code.</summary>
internal sealed class TuiModel(IPlanService plans, IRelationService relations)
{
    private const string ArchiveFilter = "archived";

    private static readonly string?[] Filters =
        [null, PlanStatus.Open, PlanStatus.InProgress, PlanStatus.Closed, PlanStatus.Cancelled, PlanStatus.Unknown, ArchiveFilter];

    private int _filter;

    public string Search { get; set; } = "";

    public bool HighOnly { get; private set; }

    public string? Filter => Filters[_filter];

    public IReadOnlyList<PlanSummary> Plans { get; private set; } = [];

    public string Message { get; private set; } = "";

    public IReadOnlyList<string> Rows => Plans
        .Select(p => $"{p.Id,-7} {p.Status,-11} {(p.Priority == PlanPriority.High ? "↑" : " ")} {Cut(p.Repo ?? "-", 14),-14} {p.Title}{Hashtags(p)}")
        .ToList();

    public string Title => $"Planstash · {Filter ?? "all"}{(HighOnly ? " · high" : "")} · {Plans.Count}";

    public void Reload()
    {
        var inText = plans.SearchContent(Search);
        Plans = plans.AllPlans()
            .Where(p => p.Availability != Availability.Missing
                && (Filter == ArchiveFilter
                    ? p.Archived
                    : (Filter is null || p.Status == Filter) && (!p.Archived || Search.Trim().Length > 0))
                && (!HighOnly || p.Priority == PlanPriority.High)
                && (Search.Trim().Length == 0 || inText.Contains(p.Id)
                    || new[] { p.Id, p.Title, p.Repo, p.Path, Hashtags(p) }.Any(f =>
                        f?.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) == true)))
            .ToList();
    }

    public void NextFilter()
    {
        _filter = (_filter + 1) % Filters.Length;
        Reload();
    }

    public void ToggleHighOnly()
    {
        HighOnly = !HighOnly;
        Reload();
    }

    public void TogglePriority(int index)
    {
        if (index < 0 || index >= Plans.Count) return;
        var plan = Plans[index];
        var next = plan.Priority == PlanPriority.High ? PlanPriority.Normal : PlanPriority.High;
        try
        {
            relations.SetPriority(plan.Id, next);
            Message = $"{plan.Id}: {next} priority";
        }
        catch (PlanstashException e)
        {
            Message = e.Message;
        }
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
            if (plan.Tags.Count > 0) lines.Add(Hashtags(plan).Trim());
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

    /// <summary>Adds and removes tags as typed: "backend -old".</summary>
    public void ChangeTags(int index, string text)
    {
        if (index < 0 || index >= Plans.Count) return;
        var words = text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return;
        try
        {
            var changed = relations.ChangeTags(Plans[index].Id,
                words.Where(w => w[0] != '-').Select(w => w.TrimStart('+')).ToList(),
                words.Where(w => w[0] == '-').Select(w => w[1..]).ToList());
            Message = $"{changed.Id}:{Hashtags(changed)}";
        }
        catch (PlanstashException e)
        {
            Message = e.Message;
        }
        Reload();
    }

    private static string Hashtags(PlanSummary plan) => string.Concat(plan.Tags.Select(t => $" #{t}"));

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";
}
