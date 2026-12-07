using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core;

namespace Planstash.Desktop;

public sealed record StatusOption(string? Value, string Label);

public sealed partial class Counter(string value) : ObservableObject
{
    public string Value { get; } = value;
    [ObservableProperty] public partial string Label { get; set; } = "";
    [ObservableProperty] public partial int Count { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed record RepoOption(long? Id, string Label);

public sealed record PlanRow(PlanSummary Plan, Strings Text)
{
    public string Title => Plan.Title;
    public string Status => Text.Status(Plan.Status);
    public string Details => string.Join("  ·  ", new[]
    {
        Plan.Repo ?? Text.NoRepository,
        Plan.Source == "file" ? Plan.Path : Text.AppRecord,
        Labels.Date(Plan.UpdatedAt, Text),
        Plan.Availability switch
        {
            Availability.Missing => Text.FileMissing,
            Availability.Unavailable => Text.SourceUnavailable,
            _ => null,
        },
    }.Where(x => x is not null));
}

public static class Labels
{
    /// <summary>Client names are self-reported by each agent.</summary>
    public static string Actor(string actor, Strings text)
    {
        if (actor == "user") return text.You;
        if (actor == "file") return text.File;
        var client = actor.StartsWith("mcp:", StringComparison.Ordinal) ? actor[4..] : actor;
        if (client.Contains("codex", StringComparison.OrdinalIgnoreCase)) return "Codex";
        if (client.Contains("claude", StringComparison.OrdinalIgnoreCase)
            || client.StartsWith("local-agent-mode", StringComparison.OrdinalIgnoreCase)) return "Claude";
        return client;
    }

    public static string Event(PlanEvent e, Strings text)
    {
        var who = Actor(e.Actor, text);
        var what = e.From is null ? text.Added(who, text.Status(e.To))
            : e.To == PlanStatus.Closed ? text.ClosedBy(who)
            : e.To == PlanStatus.Cancelled ? text.CancelledBy(who)
            : e.From is PlanStatus.Closed or PlanStatus.Cancelled ? text.Reopened(who, text.Status(e.To))
            : text.Changed(who, text.Status(e.From), text.Status(e.To));
        return $"{Date(e.At, text)}  {what}" + (e.Note is null ? "" : $": {e.Note}");
    }

    public static string Date(string utc, Strings text) =>
        DateTime.Parse(utc, null, DateTimeStyles.RoundtripKind).ToLocalTime().ToString("d MMM yyyy HH:mm", text.Culture);
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly Catalog _catalog;
    private IReadOnlyList<PlanSummary> _all = [];
    private long _sequence = -1;
    private bool _reloading;
    private string? _noteFor;

    private readonly Settings? _settings;

    public MainViewModel(Catalog catalog, Settings? settings = null)
    {
        _catalog = catalog;
        _settings = settings;
        Counters = new[] { PlanStatus.Open, PlanStatus.InProgress, PlanStatus.Closed, PlanStatus.Cancelled, PlanStatus.Unknown }
            .Select(v => new Counter(v)).ToList();
        Language = Strings.For(settings?.Language);
        T = Language;
        Translate();
        Reload();
    }

    public Catalog Catalog => _catalog;
    public IReadOnlyList<Strings> Languages => Strings.All;
    [ObservableProperty] public partial Strings T { get; set; }
    [ObservableProperty] public partial Strings Language { get; set; }

    partial void OnLanguageChanged(Strings value)
    {
        // Runs during construction too, before there is anything to redraw.
        if (T is null || value is null || value == T) return;
        T = value;
        if (_settings is not null) _settings.Language = value.Code;
        var status = NewStatus?.Value;
        Translate();
        Message = "";
        Reload();
        NewStatus = StatusOptions.FirstOrDefault(o => o.Value == status);
    }

    private void Translate()
    {
        foreach (var counter in Counters) counter.Label = T.Status(counter.Value);
        StatusOptions = PlanStatus.Settable.Select(v => new StatusOption(v, T.Status(v))).ToList();
    }

    public IReadOnlyList<Counter> Counters { get; }
    [ObservableProperty] public partial IReadOnlyList<StatusOption> StatusOptions { get; set; } = [];
    public ObservableCollection<RepoOption> Repos { get; } = [];
    public ObservableCollection<PlanRow> Rows { get; } = [];
    public ObservableCollection<string> History { get; } = [];
    public ObservableCollection<string> Accesses { get; } = [];

    [ObservableProperty] public partial RepoOption? SelectedRepo { get; set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial bool ShowMissing { get; set; }
    [ObservableProperty] public partial PlanRow? Selected { get; set; }
    [ObservableProperty] public partial string Markdown { get; set; } = "";
    [ObservableProperty] public partial string SourceInfo { get; set; } = "";
    [ObservableProperty] public partial StatusOption? NewStatus { get; set; }
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial bool IsScanning { get; set; }
    [ObservableProperty] public partial bool HasSelection { get; set; }
    [ObservableProperty] public partial bool CanUseSourceStatus { get; set; }

    partial void OnSelectedRepoChanged(RepoOption? value) => ApplyFilter();
    partial void OnSearchChanged(string value) => ApplyFilter();
    partial void OnShowMissingChanged(bool value) => ApplyFilter();
    partial void OnSelectedChanged(PlanRow? value) => ShowDetail();

    /// <summary>Reloads when any process, including an MCP server, has written to the catalog.</summary>
    public void ReloadIfChanged() => Try(() =>
    {
        if (_catalog.ChangeSequence() != _sequence) Reload();
        // Reads do not bump the change sequence, so the open plan's list is refreshed on its own.
        else if (Selected is { } row) ShowAccesses(_catalog.ListAccesses(row.Plan.Id));
    });

    private void ShowAccesses(IReadOnlyList<PlanAccess> accesses)
    {
        var lines = accesses.Select(a => $"{Labels.Date(a.At, T)}  {T.Read(Labels.Actor(a.Actor, T))}").ToList();
        if (lines.SequenceEqual(Accesses)) return;
        Accesses.Clear();
        foreach (var line in lines) Accesses.Add(line);
    }

    public void Reload()
    {
        _sequence = _catalog.ChangeSequence();
        _all = _catalog.AllPlans();

        _reloading = true;
        var repo = SelectedRepo?.Id;
        var repositories = _all.Count == 0 && _catalog.Roots().Count == 0 ? [] : _catalog.ListRepositories();
        var duplicates = repositories.GroupBy(r => r.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        Repos.Clear();
        Repos.Add(new(null, T.AllRepositories));
        foreach (var r in repositories.Where(r => _all.Any(p => p.RepoId == r.Id)))
            Repos.Add(new(r.Id, duplicates.Contains(r.Name) ? $"{r.Name} ({r.Path})" : r.Name));
        SelectedRepo = Repos.FirstOrDefault(r => r.Id == repo) ?? Repos[0];
        _reloading = false;

        ApplyFilter();
    }

    [RelayCommand]
    private void ToggleStatus(Counter counter)
    {
        var select = !counter.IsSelected;
        foreach (var c in Counters) c.IsSelected = false;
        counter.IsSelected = select;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_reloading) return;
        var scope = _all.Where(p => SelectedRepo?.Id is not { } id || p.RepoId == id).ToList();
        foreach (var counter in Counters)
            counter.Count = scope.Count(p => p.Status == counter.Value && p.Availability != Availability.Missing);

        var status = Counters.FirstOrDefault(c => c.IsSelected)?.Value;
        var compare = T.Culture.CompareInfo;
        var rows = scope.Where(p =>
                (ShowMissing ? p.Availability == Availability.Missing : p.Availability != Availability.Missing)
                && (status is null || p.Status == status)
                && (string.IsNullOrWhiteSpace(Search)
                    || new[] { p.Title, p.Repo, p.Path }.Any(f => f is not null && compare.IndexOf(f, Search.Trim(), CompareOptions.IgnoreCase) >= 0)))
            .Select(p => new PlanRow(p, T))
            .ToList();

        var selected = Selected?.Plan.Id;
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
        Selected = Rows.FirstOrDefault(r => r.Plan.Id == selected);
        Summary = T.PlansShown(rows.Count);
    }

    private void ShowDetail()
    {
        History.Clear();
        Accesses.Clear();
        HasSelection = Selected is not null;
        if (Selected is null)
        {
            Markdown = SourceInfo = "";
            CanUseSourceStatus = false;
            NewStatus = null;
            return;
        }

        // A background refresh of the same plan must not discard a half-typed note.
        if (_noteFor != Selected.Plan.Id) Note = "";
        _noteFor = Selected.Plan.Id;

        Try(() =>
        {
            var detail = _catalog.GetPlan(Selected.Plan.Id);
            var plan = detail.Plan;
            Markdown = detail.Markdown ?? $"*{T.FileUnreadable}*";
            NewStatus = StatusOptions.FirstOrDefault(o => o.Value == plan.Status);
            CanUseSourceStatus = plan.Source == "file" && plan.SourceStatus is not null && plan.SourceStatus != plan.Status;
            SourceInfo = plan.Source != "file"
                ? $"{plan.Id}  ·  {T.AppRecord}"
                : $"{plan.Id}  ·  {plan.Repo}/{plan.Path}"
                  + (CanUseSourceStatus ? $"  ·  {T.FileStatusIs(T.Status(plan.SourceStatus!))}" : "");
            foreach (var e in detail.History) History.Add(Labels.Event(e, T));
            ShowAccesses(detail.Accesses);
        });
    }

    [RelayCommand]
    private void ApplyStatus()
    {
        if (Selected is not { } row || NewStatus?.Value is not { } status) return;
        Try(() =>
        {
            _catalog.SetStatus(row.Plan.Id, status, row.Plan.Revision, string.IsNullOrWhiteSpace(Note) ? null : Note.Trim());
            Note = "";
            Message = $"{row.Plan.Id}: {T.Status(status)}";
        });
        Reload();
    }

    /// <summary>Marks several plans at once, for older files that carry no status.</summary>
    public void SetMany(IReadOnlyList<PlanRow> rows, string status)
    {
        Try(() =>
        {
            foreach (var row in rows) _catalog.SetStatus(row.Plan.Id, status, row.Plan.Revision);
            Message = T.ManyMarked(rows.Count, T.Status(status));
        });
        Reload();
    }

    [RelayCommand]
    private void UseSourceStatus()
    {
        if (Selected is not { } row) return;
        Try(() => _catalog.UseSourceStatus(row.Plan.Id));
        Reload();
    }

    public async Task ScanAsync(IReadOnlyList<string>? folders = null)
    {
        if (IsScanning) return;
        IsScanning = true;
        try
        {
            var targets = folders ?? _catalog.Roots();
            var reports = await Task.Run(() => targets.Select(f => _catalog.Scan(f)).ToList());
            var issues = reports.SelectMany(r => r.Issues).ToList();
            ShowScan(issues);
        }
        catch (PlanstashException e)
        {
            Message = e.Message;
        }
        finally
        {
            IsScanning = false;
        }
        ReloadIfChanged();
    }

    public void ShowScan(IReadOnlyList<string> issues) =>
        Message = T.LastScan(DateTime.Now.ToString("HH:mm"))
            + (issues.Count == 0 ? "" : $"  ·  {T.Warnings(issues.Count, issues[0])}");

    public void CreatePlan(string title, string markdown) => Try(() =>
    {
        var plan = _catalog.SavePlan(title, markdown, SelectedRepo?.Id);
        Reload();
        Selected = Rows.FirstOrDefault(r => r.Plan.Id == plan.Id);
        Message = T.Created(plan.Id);
    });

    public string? SelectedSourceFile() => Selected is { } row ? _catalog.SourceFile(row.Plan.Id) : null;

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (PlanstashException e)
        {
            Message = e.Code == "conflict" ? T.ChangedMeanwhile : e.Message;
        }
    }
}
