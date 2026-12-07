using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop;

public sealed partial class StatusChoice(string value, string label) : ObservableObject
{
    public string Value { get; } = value;
    public string Label { get; } = label;
    [ObservableProperty] public partial bool IsCurrent { get; set; }
}

public sealed record ThemeOption(string? Value, string Label);

public sealed record LogLine(string Date, string Text);

/// <summary>A sidebar status filter. An empty value stands for every status.</summary>
public sealed partial class Counter(string value) : ObservableObject
{
    public string Value { get; } = value;
    [ObservableProperty] public partial string Label { get; set; } = "";
    [ObservableProperty] public partial int Count { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed record RepoOption(long? Id, string Label, int Count);

public sealed record PlanRow(PlanSummary Plan)
{
    public string Title => Plan.Title;
    public string Id => Plan.Id;
    public string StatusValue => Plan.Status;
    public string Status => Localizer.Status(Plan.Status);
    public string Repository => Plan.Repo ?? Strings.NoRepository;
    public string Date => DateTime.Parse(Plan.UpdatedAt, null, DateTimeStyles.RoundtripKind).ToLocalTime().ToString("d MMM", Strings.Culture);

    public string? Warning => Plan.Availability switch
    {
        Availability.Missing => Strings.FileMissing,
        Availability.Unavailable => Strings.SourceUnavailable,
        _ => null,
    };
}

public static class Labels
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
        Counters = new[] { "", PlanStatus.Open, PlanStatus.InProgress, PlanStatus.Closed, PlanStatus.Cancelled, PlanStatus.Unknown }
            .Select(v => new Counter(v) { IsSelected = v == "" }).ToList();
        Theme = settings?.Theme;
        AutoScan = settings?.AutoScan ?? true;
        Localizer.Instance.Culture = Localizer.Resolve(settings?.Language);
        Language = Localizer.Instance.Culture;
        Translate();
        Reload();
    }

    public Catalog Catalog => _catalog;
    public IReadOnlyList<CultureInfo> Languages => Localizer.Languages;
    [ObservableProperty] public partial CultureInfo Language { get; set; }

    partial void OnLanguageChanged(CultureInfo value)
    {
        // Also runs during construction, where the language is already the active one.
        if (value is null || Equals(value, Localizer.Instance.Culture)) return;
        Localizer.Instance.Culture = value;
        if (_settings is not null) _settings.Language = value.Name;
        Translate();
        Message = "";
        Reload();
    }

    private void Translate()
    {
        foreach (var counter in Counters) counter.Label = counter.Value == "" ? Strings.AllPlans : Localizer.Status(counter.Value);
        StatusChoices = PlanStatus.Settable.Select(v => new StatusChoice(v, Localizer.Status(v))).ToList();
        ThemeOptions = [new(null, Strings.SystemTheme), new("light", Strings.LightTheme), new("dark", Strings.DarkTheme)];
        SelectedTheme = ThemeOptions.First(o => o.Value == Theme);
    }

    [ObservableProperty] public partial string? Theme { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ThemeOption> ThemeOptions { get; set; } = [];
    [ObservableProperty] public partial ThemeOption? SelectedTheme { get; set; }
    [ObservableProperty] public partial bool AutoScan { get; set; }

    partial void OnSelectedThemeChanged(ThemeOption? value)
    {
        if (value is null || value.Value == Theme) return;
        Theme = value.Value;
        if (_settings is not null) _settings.Theme = value.Value;
    }

    partial void OnAutoScanChanged(bool value)
    {
        if (_settings is not null && _settings.AutoScan != value) _settings.AutoScan = value;
    }

    public IReadOnlyList<Counter> Counters { get; }
    [ObservableProperty] public partial IReadOnlyList<StatusChoice> StatusChoices { get; set; } = [];
    public ObservableCollection<RepoOption> Repos { get; } = [];
    public ObservableCollection<PlanRow> Rows { get; } = [];
    public ObservableCollection<LogLine> History { get; } = [];
    public ObservableCollection<LogLine> Accesses { get; } = [];
    public ObservableCollection<string> Folders { get; } = [];

    [ObservableProperty] public partial RepoOption? SelectedRepo { get; set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial bool ShowMissing { get; set; }
    [ObservableProperty] public partial PlanRow? Selected { get; set; }
    [ObservableProperty] public partial string Markdown { get; set; } = "";
    [ObservableProperty] public partial string SourceInfo { get; set; } = "";
    [ObservableProperty] public partial string? FileStatusText { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool HasNoRows { get; set; }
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
        var lines = accesses.Select(a => new LogLine(Labels.Date(a.At), Localizer.Format(Strings.Read, Labels.Actor(a.Actor)))).ToList();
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
        var roots = _catalog.Roots();
        if (!roots.SequenceEqual(Folders))
        {
            Folders.Clear();
            foreach (var root in roots) Folders.Add(root);
        }
        IsEmpty = _all.Count == 0 && roots.Count == 0;

        var repositories = IsEmpty ? [] : _catalog.ListRepositories();
        var duplicates = repositories.GroupBy(r => r.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var present = _all.Where(p => p.Availability != Availability.Missing).ToList();
        Repos.Clear();
        Repos.Add(new(null, Strings.AllRepositories, present.Count));
        foreach (var r in repositories.Where(r => _all.Any(p => p.RepoId == r.Id)))
            Repos.Add(new(r.Id, duplicates.Contains(r.Name) ? $"{r.Name} ({r.Path})" : r.Name, present.Count(p => p.RepoId == r.Id)));
        SelectedRepo = Repos.FirstOrDefault(r => r.Id == repo) ?? Repos[0];
        _reloading = false;

        ApplyFilter();
    }

    [RelayCommand]
    private void ToggleStatus(Counter counter)
    {
        // Choosing the active filter again returns to every status.
        var next = counter.IsSelected ? Counters[0] : counter;
        foreach (var c in Counters) c.IsSelected = c == next;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_reloading) return;
        var scope = _all.Where(p => SelectedRepo?.Id is not { } id || p.RepoId == id).ToList();
        foreach (var counter in Counters)
            counter.Count = scope.Count(p => (counter.Value == "" || p.Status == counter.Value) && p.Availability != Availability.Missing);
        MissingCount = scope.Count(p => p.Availability == Availability.Missing);

        var status = Counters.FirstOrDefault(c => c.IsSelected && c.Value != "")?.Value;
        var compare = Localizer.Instance.Culture.CompareInfo;
        var rows = scope.Where(p =>
                (ShowMissing ? p.Availability == Availability.Missing : p.Availability != Availability.Missing)
                && (status is null || p.Status == status)
                && (string.IsNullOrWhiteSpace(Search)
                    || new[] { p.Title, p.Repo, p.Path }.Any(f => f is not null && compare.IndexOf(f, Search.Trim(), CompareOptions.IgnoreCase) >= 0)))
            .Select(p => new PlanRow(p))
            .ToList();

        var selected = Selected?.Plan.Id;
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
        Selected = Rows.FirstOrDefault(r => r.Plan.Id == selected);
        Summary = Localizer.Format(Strings.PlansShown, rows.Count);
        HasNoRows = rows.Count == 0;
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
            FileStatusText = null;
            return;
        }

        // A background refresh of the same plan must not discard a half-typed note.
        if (_noteFor != Selected.Plan.Id) Note = "";
        _noteFor = Selected.Plan.Id;

        Try(() =>
        {
            var detail = _catalog.GetPlan(Selected.Plan.Id);
            var plan = detail.Plan;
            Markdown = detail.Markdown ?? $"*{Strings.FileUnreadable}*";
            foreach (var choice in StatusChoices) choice.IsCurrent = choice.Value == plan.Status;
            CanUseSourceStatus = plan.Source == "file" && plan.SourceStatus is not null && plan.SourceStatus != plan.Status;
            SourceInfo = plan.Source != "file"
                ? $"{plan.Id}  ·  {Strings.AppRecord}"
                : $"{plan.Id}  ·  {plan.Repo}/{plan.Path}";
            FileStatusText = CanUseSourceStatus ? Localizer.Format(Strings.FileStatusIs, Localizer.Status(plan.SourceStatus!)) : null;
            foreach (var e in detail.History) History.Add(Labels.Event(e));
            ShowAccesses(detail.Accesses);
        });
    }

    [ObservableProperty] public partial int MissingCount { get; set; }

    [RelayCommand]
    private void ApplyStatus(string status)
    {
        // Pressing the current status again changes nothing and keeps the typed note.
        if (Selected is not { } row || row.Plan.Status == status) return;
        Try(() =>
        {
            _catalog.SetStatus(row.Plan.Id, status, row.Plan.Revision, string.IsNullOrWhiteSpace(Note) ? null : Note.Trim());
            Note = "";
            Message = $"{row.Plan.Id}: {Localizer.Status(status)}";
        });
        Reload();
    }

    /// <summary>Marks several plans at once, for older files that carry no status.</summary>
    public void SetMany(IReadOnlyList<PlanRow> rows, string status)
    {
        Try(() =>
        {
            foreach (var row in rows) _catalog.SetStatus(row.Plan.Id, status, row.Plan.Revision);
            Message = Localizer.Format(Strings.ManyMarked, rows.Count, Localizer.Status(status));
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
        Message = Localizer.Format(Strings.LastScan, DateTime.Now.ToString("HH:mm"))
            + (issues.Count == 0 ? "" : $"  ·  {Localizer.Format(Strings.Warnings, issues.Count, issues[0])}");

    public void RemoveFolder(string path)
    {
        Try(() => _catalog.RemoveRoot(path));
        Reload();
    }

    public void CreatePlan(string title, string markdown, long? repoId) => Try(() =>
    {
        var plan = _catalog.SavePlan(title, markdown, repoId);
        Reload();
        Selected = Rows.FirstOrDefault(r => r.Plan.Id == plan.Id);
        Message = Localizer.Format(Strings.Created, plan.Id);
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
            Message = e.Code == "conflict" ? Strings.ChangedMeanwhile : e.Message;
        }
    }
}
