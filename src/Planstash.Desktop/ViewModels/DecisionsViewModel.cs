using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

/// <summary>The decisions recorded on plans, per repository, with search and a filter for superseded ones.</summary>
public sealed partial class DecisionsViewModel(IDecisionService decisions, IRepositoryService repositories) : ObservableObject
{
    private const int PageSize = 50;

    private string? _cursor;
    private bool _loading;

    public ObservableCollection<DecisionRow> Rows { get; } = [];
    public ObservableCollection<FilterOption> Repos { get; } = [];
    public ObservableCollection<FilterOption> States { get; } = [];

    [ObservableProperty] public partial string? Query { get; set; }
    [ObservableProperty] public partial FilterOption? Repo { get; set; }
    [ObservableProperty] public partial FilterOption? State { get; set; }
    [ObservableProperty] public partial bool HasMore { get; set; }
    [ObservableProperty] public partial bool HasNone { get; set; }
    [ObservableProperty] public partial string EmptyText { get; set; } = "";

    partial void OnQueryChanged(string? value) => Restart();
    partial void OnRepoChanged(FilterOption? value) => Restart();
    partial void OnStateChanged(FilterOption? value) => Restart();

    /// <summary>Reloads the repositories and the list, keeping the chosen filters. Also used after a language change.</summary>
    public void Refresh()
    {
        _loading = true;
        var repo = Repo?.Value;
        var repoOptions = repositories.ListRepositories()
            .Select(r => new FilterOption(r.Id.ToString(CultureInfo.InvariantCulture), r.Name))
            .Prepend(new(null, Strings.AllRepositories))
            .ToList();
        Fill(Repos, repoOptions);
        Repo = Repos.FirstOrDefault(o => o.Value == repo) ?? Repos[0];

        var state = State?.Value ?? "active";
        Fill(States, [new("active", Strings.DecisionsActive), new("superseded", Strings.DecisionsSuperseded),
            new("all", Strings.DecisionsAll)]);
        State = States.First(o => o.Value == state);
        _loading = false;

        Load(append: false);
    }

    [RelayCommand]
    private void ShowMore() => Load(append: true);

    /// <summary>Marks the decision as superseded, or current again.</summary>
    public void Toggle(DecisionRow row)
    {
        decisions.SetSuperseded(row.NoteId, !row.Superseded);
        Refresh();
    }

    private void Restart() => Load(append: false);

    private void Load(bool append)
    {
        if (_loading) return;
        var repoId = Repo?.Value is { } value ? long.Parse(value, CultureInfo.InvariantCulture) : (long?)null;
        var filter = State?.Value switch
        {
            "superseded" => DecisionFilter.Superseded,
            "all" => DecisionFilter.All,
            _ => DecisionFilter.Active,
        };
        var page = decisions.ListDecisions(repoId, Query, filter, PageSize, append ? _cursor : null);
        _cursor = page.NextCursor;
        var rows = page.Decisions.Select(Row).ToList();
        if (append) foreach (var row in rows) Rows.Add(row);
        else if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            foreach (var row in rows) Rows.Add(row);
        }
        HasMore = _cursor is not null;
        HasNone = Rows.Count == 0;
        EmptyText = string.IsNullOrWhiteSpace(Query) && repoId is null && filter != DecisionFilter.Superseded
            ? Strings.NoDecisions
            : Strings.NoMatchingDecisions;
    }

    private static DecisionRow Row(DecisionNote d)
    {
        var meta = string.Join(" · ", new[] { d.Repo, HistoryFormatter.Actor(d.Actor), HistoryFormatter.Date(d.At) }
            .Where(s => !string.IsNullOrEmpty(s)));
        return new DecisionRow(d.NoteId, d.PlanId, $"{d.PlanId} · {d.PlanTitle}", meta, d.Body, d.SupersededAt is not null);
    }

    private static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        var next = items.ToList();
        if (next.SequenceEqual(target)) return;
        target.Clear();
        foreach (var item in next) target.Add(item);
    }
}
