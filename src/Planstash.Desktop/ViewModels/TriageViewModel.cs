using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>Goes through old and statusless plans one at a time.</summary>
public sealed partial class TriageViewModel : ObservableObject
{
    private static readonly TimeSpan Old = TimeSpan.FromDays(30);

    private readonly IPlanService _plans;
    private readonly Queue<string> _queue;
    private readonly int _total;
    private PlanSummary? _current;

    public TriageViewModel(IPlanService plans)
    {
        _plans = plans;
        var limit = (DateTime.UtcNow - Old).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        // No status at all, or open and untouched for a month. Oldest first.
        _queue = new(plans.AllPlans()
            .Where(p => p.Availability == Availability.Ok && p.Claim is not { IsStale: false }
                && (p.Status == PlanStatus.Unknown || p.Status == PlanStatus.Open && string.CompareOrdinal(p.UpdatedAt, limit) < 0))
            .OrderBy(p => p.UpdatedAt, StringComparer.Ordinal)
            .Select(p => p.Id));
        _total = _queue.Count;
        Next();
    }

    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Details { get; set; } = "";
    [ObservableProperty] public partial string Markdown { get; set; } = "";
    [ObservableProperty] public partial string Position { get; set; } = "";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial bool HasPlan { get; set; }

    [RelayCommand]
    private void Mark(string status)
    {
        if (_current is not { } plan) return;
        try
        {
            _plans.SetStatus(plan.Id, status, plan.Revision);
            Message = $"{plan.Id}: {Localizer.Status(status)}";
        }
        catch (PlanstashException e)
        {
            Message = e.Code == "conflict" ? Strings.ChangedMeanwhile : e.Message;
        }
        Next();
    }

    [RelayCommand]
    private void Later()
    {
        Message = "";
        Next();
    }

    private void Next()
    {
        _current = null;
        while (_current is null && _queue.TryDequeue(out var id))
        {
            try
            {
                var detail = _plans.GetPlan(id);
                _current = detail.Plan;
                Title = detail.Plan.Title;
                Details = string.Join("  ·  ", new[]
                {
                    detail.Plan.Id, detail.Plan.Repo, detail.Plan.Path, Localizer.Status(detail.Plan.Status),
                    HistoryFormatter.Date(detail.Plan.UpdatedAt),
                }.OfType<string>());
                Markdown = detail.Markdown ?? $"*{Strings.FileUnreadable}*";
            }
            catch (PlanstashException)
            {
                // Gone since the list was made.
            }
        }
        HasPlan = _current is not null;
        Position = HasPlan ? Localizer.Format(Strings.TriagePosition, _total - _queue.Count, _total) : Strings.TriageDone;
        if (!HasPlan) (Title, Details, Markdown) = ("", "", "");
    }
}
