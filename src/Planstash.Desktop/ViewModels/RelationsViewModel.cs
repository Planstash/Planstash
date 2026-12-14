using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>Priority, group, tags and dependencies of the selected plan.</summary>
public sealed partial class RelationsViewModel(IRelationService relations) : ObservableObject
{
    private string? _id;
    private bool _loading;
    private IReadOnlyList<string> _tags = [];

    /// <summary>Raised after a change, with an error message when it was refused.</summary>
    public event Action<string?>? Changed;

    public ObservableCollection<RelationRow> Dependencies { get; } = [];
    public ObservableCollection<RelationRow> Dependents { get; } = [];
    public ObservableCollection<string> Candidates { get; } = [];
    public ObservableCollection<string> GroupNames { get; } = [];

    [ObservableProperty] public partial bool IsHighPriority { get; set; }
    [ObservableProperty] public partial string GroupName { get; set; } = "";
    [ObservableProperty] public partial string TagText { get; set; } = "";
    [ObservableProperty] public partial string NewDependency { get; set; } = "";
    [ObservableProperty] public partial string? BlockedText { get; set; }

    public void Show(PlanDetail detail, IEnumerable<PlanSummary> all)
    {
        _loading = true;
        var plan = detail.Plan;
        // Text being typed survives a refresh of the same plan.
        var same = _id == plan.Id;
        _id = plan.Id;
        IsHighPriority = plan.Priority == PlanPriority.High;
        if (!same || GroupName.Length == 0) GroupName = plan.Group ?? "";
        if (!same) NewDependency = "";
        // Unchanged text follows the plan, also when an agent tags it; typed text stays.
        if (!same || TagText == string.Join(", ", _tags)) TagText = string.Join(", ", plan.Tags);
        _tags = plan.Tags;
        Fill(Dependencies, detail.Dependencies.Select(d => new RelationRow(d)));
        Fill(Dependents, detail.Dependents.Select(d => new RelationRow(d)));
        Fill(Candidates, all.Where(p => p.Id != plan.Id && p.Availability != Availability.Missing)
            .Select(p => string.Join(" · ", new[] { p.Id, p.Title, p.Repo }.OfType<string>())));
        Fill(GroupNames, relations.ListGroups().Select(g => g.Name));
        BlockedText = plan.BlockedBy.Count == 0 ? null : Localizer.Format(Strings.BlockedBy, string.Join(", ", plan.BlockedBy));
        _loading = false;
    }

    public void Clear()
    {
        _loading = true;
        Dependencies.Clear();
        Dependents.Clear();
        IsHighPriority = false;
        BlockedText = null;
        _loading = false;
    }

    partial void OnIsHighPriorityChanged(bool value)
    {
        if (!_loading) Apply(id => relations.SetPriority(id, value ? PlanPriority.High : PlanPriority.Normal));
    }

    [RelayCommand]
    private void SetGroup() => Apply(id => relations.SetGroup(id, GroupName));

    [RelayCommand]
    private void SetTags()
    {
        var wanted = TagNames.Split(TagText);
        var current = _tags;
        Apply(id => relations.ChangeTags(id, wanted.Except(current).ToList(), current.Except(wanted).ToList()));
    }

    [RelayCommand]
    private void AddDependency()
    {
        // A suggestion starts with the id; a typed id works too.
        var other = NewDependency.Split('·')[0].Trim();
        if (other.Length == 0) return;
        NewDependency = "";
        Apply(id => relations.AddDependency(id, other));
    }

    [RelayCommand]
    private void RemoveDependency(RelationRow row) => Apply(id => relations.RemoveDependency(id, row.Id));

    private void Apply(Func<string, PlanSummary> change)
    {
        if (_id is not { } id) return;
        try
        {
            change(id);
            Changed?.Invoke(null);
        }
        catch (PlanstashException e)
        {
            Changed?.Invoke(e.Message);
        }
    }

    private static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        var next = items.ToList();
        if (next.SequenceEqual(target)) return;
        target.Clear();
        foreach (var item in next) target.Add(item);
    }
}
