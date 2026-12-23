using CommunityToolkit.Mvvm.ComponentModel;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>
/// Changes the title and text of a plan saved in Planstash. A version written by someone else in the meantime
/// is replaced only after the user has been told about it.
/// </summary>
public sealed partial class PlanEditViewModel : ObservableObject
{
    private readonly IPlanService _plans;
    private (string Title, string Text) _known;

    public PlanEditViewModel(IPlanService plans, string id)
    {
        _plans = plans;
        Id = id;
        var detail = plans.GetPlan(id);
        _known = (detail.Plan.Title, detail.Markdown ?? "");
        (Title, Text) = _known;
        NewLine = _known.Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        SaveLabel = Strings.Save;
        ClaimText = detail.Plan.Claim is { IsStale: false } claim ? HistoryFormatter.Claim(claim) : null;
    }

    public string Id { get; }

    public string NewLine { get; }

    public string? ClaimText { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSave))] public partial string Title { get; set; }
    [ObservableProperty] public partial string Text { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial string SaveLabel { get; set; }

    public bool CanSave => !string.IsNullOrWhiteSpace(Title);

    public bool IsChanged => (Title, Text) != _known;

    public bool Save()
    {
        if (!CanSave) return false;
        try
        {
            var now = _plans.GetPlan(Id);
            var current = (now.Plan.Title, Text: now.Markdown ?? "");
            if (current != _known && current != (Title.Trim(), Text))
            {
                _known = current;
                (Message, SaveLabel) = (Strings.EditConflict, Strings.SaveAnyway);
                return false;
            }
            _plans.UpdatePlan(Id, Text, now.Plan.Revision, Title);
            _known = (Title, Text);
            return true;
        }
        catch (Exception e) when (MainViewModel.IsCatalogError(e))
        {
            Message = e is PlanstashException { Code: "conflict" } ? Strings.EditConflict : e.Message;
            return false;
        }
    }
}
