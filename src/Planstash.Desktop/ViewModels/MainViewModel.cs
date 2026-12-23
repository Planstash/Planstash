using System.Collections.ObjectModel;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly IPlanService _plans;
    private readonly IRepositoryService _repositories;
    private readonly IAccessLog _accessLog;
    private readonly IScanService _scans;
    private readonly IClaimService _claims;
    private readonly IRelationService _relations;
    private readonly ICommitService _commits;
    private readonly IStalenessService? _staleness;
    private IReadOnlyDictionary<string, PlanStaleness> _judged = new Dictionary<string, PlanStaleness>();
    private readonly IConflictService? _conflicts;
    private readonly IQuestionService _questions;
    private (string Id, string ClaimedAt, ClaimCommit? Commit, DateTime CheckedAt)? _commit;
    private (string Id, string? ClaimedAt, string? Text)? _conflict;
    private IReadOnlyList<PlanSummary> _all = [];
    private long _sequence = -1;
    private bool _reloading;
    private string? _noteFor;
    private string? _outputFor;
    private readonly PlanNotices _notices;
    private bool _scannedOnce;
    private bool _catchingUp;

    private readonly ISettingsStore? _settings;
    private readonly IVerifyService? _verify;

    public MainViewModel(
        IPlanService plans, IRepositoryService repositories, IAccessLog accessLog, IScanService scans, IClaimService claims,
        IRelationService relations, ICommitService commits, IQuestionService questions, ISettingsStore? settings = null, IStalenessService? staleness = null, IConflictService? conflicts = null, IVerifyService? verify = null)
    {
        _questions = questions;
        _staleness = staleness;
        _verify = verify;
        _notices = new(id => claims.ListNotes(id));
        _relations = relations;
        _commits = commits;
        _conflicts = conflicts;
        Relations = new(relations);
        Relations.Changed += error =>
        {
            Reload();
            Message = error ?? "";
        };
        _claims = claims;
        _plans = plans;
        _repositories = repositories;
        _accessLog = accessLog;
        _scans = scans;
        _settings = settings;
        Counters = new[] { "", PlanStatus.Open, PlanStatus.InProgress, PlanStatus.Closed, PlanStatus.Cancelled, PlanStatus.Unknown }
            .Select(v => new Counter(v) { IsSelected = v == "" }).ToList();
        Theme = settings?.Theme;
        AutoScan = settings?.AutoScan ?? true;
        Notifications = settings?.Notifications ?? true;
        ShowLog = settings?.ShowLog ?? false;
        Localizer.Instance.Culture = Localizer.Resolve(settings?.Language);
        Language = Localizer.Instance.Culture;
        Translate();
        Reload();
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from XAML through the instance.")]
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
        UpdateLastScanText();
        foreach (var counter in Counters) counter.Label = counter.Value == "" ? Strings.AllPlans : Localizer.Status(counter.Value);
        StatusChoices = PlanStatus.Settable.Select(v => new StatusChoice(v, Localizer.Status(v))).ToList();
        ThemeOptions = [new(null, Strings.SystemTheme), new("light", Strings.LightTheme), new("dark", Strings.DarkTheme)];
        SelectedTheme = ThemeOptions.First(o => o.Value == Theme);
    }

    private void LoadArchiveOptions()
    {
        var days = _plans.ArchiveAfterDays();
        // A value set from the command line is offered too.
        var options = new[] { 7, 30, 90, 180, 365, days }.Where(d => d > 0).Distinct().Order().Append(0)
            .Select(d => new FilterOption(d.ToString(CultureInfo.InvariantCulture),
                d == 0 ? Strings.ArchiveNever : d.ToString(Localizer.Instance.Culture)))
            .ToList();
        if (!options.SequenceEqual(ArchiveOptions)) ArchiveOptions = options;
        SelectedArchiveOption = ArchiveOptions.First(o => o.Value == days.ToString(CultureInfo.InvariantCulture));
    }

    [ObservableProperty] public partial IReadOnlyList<FilterOption> ArchiveOptions { get; set; } = [];
    [ObservableProperty] public partial FilterOption? SelectedArchiveOption { get; set; }

    partial void OnSelectedArchiveOptionChanged(FilterOption? value)
    {
        // Also set while loading, which must not write.
        if (_reloading || value?.Value is not { } text) return;
        Try(() => _plans.SetArchiveAfterDays(int.Parse(text, CultureInfo.InvariantCulture)));
        Reload();
    }

    [ObservableProperty] public partial string? Theme { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ThemeOption> ThemeOptions { get; set; } = [];
    [ObservableProperty] public partial ThemeOption? SelectedTheme { get; set; }
    [ObservableProperty] public partial bool AutoScan { get; set; }
    [ObservableProperty] public partial bool Notifications { get; set; }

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

    partial void OnShowLogChanged(bool value)
    {
        if (_settings is not null && _settings.ShowLog != value) _settings.ShowLog = value;
    }

    partial void OnNotificationsChanged(bool value)
    {
        if (_settings is not null && _settings.Notifications != value) _settings.Notifications = value;
    }

    public event Action<PlanNotice>? Noticed;

    public IReadOnlyList<Counter> Counters { get; }
    [ObservableProperty] public partial IReadOnlyList<StatusChoice> StatusChoices { get; set; } = [];
    public ObservableCollection<RepoOption> Repos { get; } = [];
    public ObservableCollection<GroupOption> Groups { get; } = [];
    public RelationsViewModel Relations { get; }

    [ObservableProperty] public partial GroupOption? SelectedGroup { get; set; }
    [ObservableProperty] public partial bool HasGroups { get; set; }

    partial void OnSelectedGroupChanged(GroupOption? value) => ApplyFilter();

    public ObservableCollection<TagOption> Tags { get; } = [];
    [ObservableProperty] public partial TagOption? SelectedTag { get; set; }
    [ObservableProperty] public partial bool HasTags { get; set; }

    partial void OnSelectedTagChanged(TagOption? value) => ApplyFilter();
    public ObservableCollection<PlanRow> Rows { get; } = [];
    public ObservableCollection<LogLine> History { get; } = [];
    public ObservableCollection<LogLine> Accesses { get; } = [];
    public ObservableCollection<LogLine> Notes { get; } = [];
    public ObservableCollection<QuestionRow> Questions { get; } = [];
    public ObservableCollection<DiffRow> Changes { get; } = [];

    private const int MaxDiffRows = 1000;
    private const int QuestionsTab = 4;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDiffShown))] public partial bool HasChanges { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDiffShown))] public partial bool ShowChanges { get; set; }
    [ObservableProperty] public partial string ChangesText { get; set; } = "";
    [ObservableProperty] public partial string? MoreChangesText { get; set; }

    public bool IsDiffShown => HasChanges && ShowChanges;

    // The verify command of the open plan, or null when it declares none.
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanRunVerify))] public partial string? VerifyCommandText { get; set; }
    [ObservableProperty] public partial string VerifyResultText { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsVerifyOutputShown))] public partial string VerifyOutputText { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsVerifyOutputShown))] public partial bool ShowVerifyOutput { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanRunVerify))] public partial bool IsVerifying { get; set; }

    public bool IsVerifyOutputShown => ShowVerifyOutput && VerifyOutputText.Length > 0;

    public bool CanRunVerify => VerifyCommandText is not null && !IsVerifying;

    [ObservableProperty] public partial string? ClaimText { get; set; }
    [ObservableProperty] public partial string? CommitText { get; set; }
    [ObservableProperty] public partial bool IsQuiet { get; set; }
    public Task CommitLookup { get; private set; } = Task.CompletedTask;
    [ObservableProperty] public partial string? ConflictText { get; set; }
    public Task ConflictLookup { get; private set; } = Task.CompletedTask;
    [ObservableProperty] public partial bool IsLost { get; set; }
    [ObservableProperty] public partial string? OutdatedText { get; set; }
    [ObservableProperty] public partial FilterOption? RelinkTarget { get; set; }
    public ObservableCollection<FilterOption> RelinkTargets { get; } = [];
    public ObservableCollection<string> Folders { get; } = [];

    [ObservableProperty] public partial RepoOption? SelectedRepo { get; set; }
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial bool ShowMissing { get; set; }
    [ObservableProperty] public partial bool HighOnly { get; set; }
    [ObservableProperty] public partial int HighCount { get; set; }
    [ObservableProperty] public partial bool ShowHighFilter { get; set; }
    [ObservableProperty] public partial bool ShowArchived { get; set; }
    [ObservableProperty] public partial int ArchivedCount { get; set; }
    [ObservableProperty] public partial bool ShowArchiveFilter { get; set; }
    [ObservableProperty] public partial PlanRow? Selected { get; set; }
    [ObservableProperty] public partial string Markdown { get; set; } = "";
    [ObservableProperty] public partial string SourceInfo { get; set; } = "";
    [ObservableProperty] public partial string? HeaderTitle { get; set; }
    [ObservableProperty] public partial bool ShowLog { get; set; }
    [ObservableProperty] public partial int LogTab { get; set; }
    [ObservableProperty] public partial string? FileStatusText { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool HasNoRows { get; set; }
    [ObservableProperty] public partial string Note { get; set; } = "";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial bool IsScanning { get; set; }
    [ObservableProperty] public partial bool HasSelection { get; set; }
    [ObservableProperty] public partial bool CanEdit { get; set; }
    [ObservableProperty] public partial bool CanDelete { get; set; }
    [ObservableProperty] public partial bool CanUseSourceStatus { get; set; }
    [ObservableProperty] public partial bool WaitingOnly { get; set; }
    [ObservableProperty] public partial int WaitingCount { get; set; }
    [ObservableProperty] public partial bool ShowWaitingFilter { get; set; }
    [ObservableProperty] public partial bool IsWaiting { get; set; }
    [ObservableProperty] public partial string WaitingText { get; set; } = "";
    [ObservableProperty] public partial string AnswerText { get; set; } = "";

    partial void OnSelectedRepoChanged(RepoOption? value) => ApplyFilter();
    partial void OnSearchChanged(string value) => ApplyFilter();
    partial void OnShowMissingChanged(bool value)
    {
        if (value) ShowArchived = false;
        ApplyFilter();
    }

    // The repository and tag counts are those of the list in view, so they are counted again.
    partial void OnShowArchivedChanged(bool value)
    {
        if (value)
        {
            ShowMissing = false;
            foreach (var counter in Counters) counter.IsSelected = counter == Counters[0];
        }
        _reloading = true;
        try
        {
            Try(LoadFilters);
        }
        finally
        {
            _reloading = false;
        }
        ApplyFilter();
    }
    partial void OnHighOnlyChanged(bool value) => ApplyFilter();
    partial void OnWaitingOnlyChanged(bool value) => ApplyFilter();
    partial void OnSelectedChanged(PlanRow? value) => ShowDetail();

    /// <summary>Reloads when any process, including an MCP server, has written to the catalog.</summary>
    public void ReloadIfChanged() => Try(() =>
    {
        // A claim running out writes nothing, so it is watched by the clock.
        var expired = _all.Any(p => p.Claim is { IsStale: false } claim
            && string.CompareOrdinal(claim.ExpiresAt, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)) < 0);
        if (_repositories.ChangeSequence() != _sequence || expired) Reload();
        // Reads do not bump the change sequence, so the open plan's list is refreshed on its own.
        else if (Selected is { } row)
        {
            if (ShowAccesses(_accessLog.ListAccesses(row.Plan.Id))) LoadChanges(row.Plan.Id);
            // Neither do commits, and asking Git every tick would be wasteful.
            if (_commit is { } last && DateTime.UtcNow - last.CheckedAt > TimeSpan.FromMinutes(1))
            {
                _commit = last with { CheckedAt = DateTime.UtcNow };
                CommitLookup = ShowCommitAsync(row.Plan);
                ConflictLookup = ShowConflictsAsync(row.Plan);
            }
        }
    });

    private void LoadChanges(string id)
    {
        var changes = _plans.ChangesSinceRead(id);
        var rows = changes?.Lines.Take(MaxDiffRows).Select(l => new DiffRow(l.Kind, l.Text)).ToList() ?? [];
        ChangesText = changes is null ? "" : Localizer.Format(changes.Since switch
        {
            ChangeBase.AgentRead => Strings.ChangesSinceRead,
            ChangeBase.PreviousVersion => Strings.ChangesSincePrevious,
            _ => Strings.ChangesSinceOldest,
        }, HistoryFormatter.Date(changes.At));
        MoreChangesText = changes?.Lines.Count > MaxDiffRows
            ? Localizer.Format(Strings.MoreChangedLines, changes.Lines.Count - MaxDiffRows)
            : null;
        HasChanges = rows.Count > 0;
        if (rows.SequenceEqual(Changes)) return;
        Changes.Clear();
        foreach (var row in rows) Changes.Add(row);
    }

    private bool ShowAccesses(IReadOnlyList<PlanAccess> accesses)
    {
        var lines = accesses.Select(a => new LogLine(HistoryFormatter.Date(a.At), Localizer.Format(Strings.Read, HistoryFormatter.Actor(a.Actor)))).ToList();
        if (lines.SequenceEqual(Accesses)) return false;
        Accesses.Clear();
        foreach (var line in lines) Accesses.Add(line);
        return true;
    }

    public event Action? RowsReplacing;

    public event Action? RowsReplaced;

    public void Reload() => Try(Load);

    private void Load()
    {
        _sequence = _repositories.ChangeSequence();
        _all = _plans.AllPlans();
        _judged = _staleness?.ForPlans(_all) ?? _judged;

        _reloading = true;
        try
        {
            LoadArchiveOptions();
            LoadFilters();
        }
        finally
        {
            _reloading = false;
        }

        ApplyFilter();

        // Observed even when nothing is announced, so turning notifications on does not replay what passed.
        var notices = _notices.Observe(_all);
        if (!Notifications || _catchingUp) return;
        foreach (var notice in notices) Noticed?.Invoke(notice);
    }

    private void LoadFilters()
    {
        var repo = SelectedRepo?.Id;
        var roots = _repositories.Roots();
        if (!roots.SequenceEqual(Folders))
        {
            Folders.Clear();
            foreach (var root in roots) Folders.Add(root);
        }
        IsEmpty = _all.Count == 0 && roots.Count == 0;

        var repositories = IsEmpty ? [] : _repositories.ListRepositories();
        var duplicates = repositories.GroupBy(r => r.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var present = _all.Where(p => p.Availability != Availability.Missing && p.Archived == ShowArchived).ToList();
        Repos.Clear();
        Repos.Add(new(null, Strings.AllRepositories, present.Count));
        foreach (var r in repositories.Where(r => _all.Any(p => p.RepoId == r.Id)))
            Repos.Add(new(r.Id, duplicates.Contains(r.Name) ? $"{r.Name} ({r.Path})" : r.Name, present.Count(p => p.RepoId == r.Id)));
        SelectedRepo = Repos.FirstOrDefault(r => r.Id == repo) ?? Repos[0];

        var group = SelectedGroup?.Name;
        var groups = _relations.ListGroups();
        HasGroups = groups.Count > 0;
        Groups.Clear();
        Groups.Add(new(null, Strings.AllGroups, ""));
        foreach (var g in groups) Groups.Add(new(g.Name, g.Name, $"{g.Done}/{g.Total}"));
        SelectedGroup = Groups.FirstOrDefault(g => g.Name == group) ?? Groups[0];

        var tag = SelectedTag?.Name;
        var tags = present.SelectMany(p => p.Tags).CountBy(t => t).OrderBy(t => t.Key, StringComparer.CurrentCulture).ToList();
        HasTags = tags.Count > 0;
        Tags.Clear();
        Tags.Add(new(null, Strings.AllTags, null));
        foreach (var (name, count) in tags) Tags.Add(new(name, $"#{name}", count));
        SelectedTag = Tags.FirstOrDefault(t => t.Name == tag) ?? Tags[0];
    }

    [RelayCommand]
    private void ToggleStatus(Counter counter)
    {
        // Choosing the active filter again returns to every status.
        var next = counter.IsSelected && !ShowMissing && !ShowArchived ? Counters[0] : counter;
        foreach (var c in Counters) c.IsSelected = c == next;
        if (ShowMissing) ShowMissing = false;
        else if (ShowArchived) ShowArchived = false;
        else ApplyFilter();
    }

    [RelayCommand]
    private void LeaveMissing() => ShowMissing = false;

    private void ApplyFilter()
    {
        if (_reloading) return;
        var scope = _all.Where(p => (SelectedRepo?.Id is not { } id || p.RepoId == id)
            && (SelectedGroup?.Name is not { } group || string.Equals(p.Group, group, StringComparison.OrdinalIgnoreCase))
            && (SelectedTag?.Name is not { } tag || p.Tags.Contains(tag))).ToList();
        foreach (var counter in Counters)
            counter.Count = scope.Count(p => (counter.Value == "" || p.Status == counter.Value) && p.Availability != Availability.Missing
                && !p.Archived);
        MissingCount = scope.Count(p => p.Availability == Availability.Missing);
        if (ShowMissing && MissingCount == 0)
        {
            ShowMissing = false;
            return;
        }

        WaitingCount = scope.Count(p => p.Waiting && p.Availability != Availability.Missing && !p.Archived);
        ShowWaitingFilter = WaitingOnly || WaitingCount > 0;

        ArchivedCount = scope.Count(p => p.Archived && p.Availability != Availability.Missing);
        ShowArchiveFilter = ArchivedCount > 0;
        if (ShowArchived && ArchivedCount == 0)
        {
            ShowArchived = false;
            return;
        }

        HighCount = scope.Count(p => p.Priority == PlanPriority.High && p.Availability != Availability.Missing
            && p.Archived == ShowArchived);
        ShowHighFilter = HighOnly || HighCount > 0;

        var status = Counters.FirstOrDefault(c => c.IsSelected && c.Value != "")?.Value;
        var compare = Localizer.Instance.Culture.CompareInfo;
        var inText = string.IsNullOrWhiteSpace(Search) ? null : _plans.SearchContent(Search, compare);
        var rows = scope.Where(p =>
                (ShowMissing ? p.Availability == Availability.Missing : p.Availability != Availability.Missing
                    // A search looks everywhere; without one the archive is a list of its own.
                    && (ShowArchived ? p.Archived : !p.Archived || inText is not null))
                && (status is null || p.Status == status)
                && (!HighOnly || p.Priority == PlanPriority.High)
                && (!WaitingOnly || p.Waiting)
                && (string.IsNullOrWhiteSpace(Search)
                    || inText!.Contains(p.Id)
                    || new[] { p.Id, p.Title, p.Repo, p.Path }.Concat(p.Tags.Select(t => $"#{t}")).Any(f => f is not null && compare.IndexOf(f, Search.Trim(), CompareOptions.IgnoreCase) >= 0)))
            .Select(p => new PlanRow(p) { Staleness = _judged.GetValueOrDefault(p.Id) })
            .ToList();

        RowsReplacing?.Invoke();
        var selected = Selected?.Plan.Id;
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
        Selected = Rows.FirstOrDefault(r => r.Plan.Id == selected);
        RowsReplaced?.Invoke();
        Summary = Localizer.Format(Strings.PlansShown, rows.Count);
        HasNoRows = rows.Count == 0;
    }

    private void ShowDetail()
    {
        History.Clear();
        Accesses.Clear();
        Notes.Clear();
        Changes.Clear();
        HasChanges = false;
        VerifyCommandText = null;
        VerifyResultText = VerifyOutputText = "";
        ClaimText = null;
        CommitText = null;
        ConflictText = null;
        IsQuiet = false;
        IsLost = false;
        OutdatedText = null;
        RelinkTargets.Clear();
        Questions.Clear();
        IsWaiting = false;
        WaitingText = "";
        if (Selected is null) Relations.Clear();
        HasSelection = Selected is not null;
        if (Selected is null)
        {
            Markdown = SourceInfo = "";
            HeaderTitle = null;
            CanEdit = CanDelete = CanUseSourceStatus = false;
            FileStatusText = null;
            return;
        }

        // A background refresh of the same plan must not discard a half-typed note.
        if (_noteFor != Selected.Plan.Id) (Note, ShowChanges, AnswerText, _outputFor) = ("", false, "", null);
        _noteFor = Selected.Plan.Id;

        Try(() =>
        {
            var detail = _plans.GetPlan(Selected.Plan.Id);
            var plan = detail.Plan;
            Markdown = detail.Markdown ?? $"*{Strings.FileUnreadable}*";
            HeaderTitle = ShowsTitle(Markdown, plan.Title) ? null : plan.Title;
            foreach (var choice in StatusChoices) choice.IsCurrent = choice.Value == plan.Status;
            CanEdit = plan.Source == PlanSource.App;
            CanDelete = plan.CanDelete;
            CanUseSourceStatus = plan.Source == "file" && plan.SourceStatus is not null && plan.SourceStatus != plan.Status;
            SourceInfo = plan.Source != "file"
                ? $"{plan.Id}  ·  {Strings.AppRecord}"
                : $"{plan.Id}  ·  {plan.Repo}/{plan.Path}";
            FileStatusText = CanUseSourceStatus ? Localizer.Format(Strings.FileStatusIs, Localizer.Status(plan.SourceStatus!)) : null;
            foreach (var e in detail.History) History.Add(HistoryFormatter.Event(e));
            foreach (var question in detail.Questions) Questions.Add(new(question));
            if (Questions.Count == 0 && LogTab == QuestionsTab) LogTab = 0;
            if (detail.Questions.FirstOrDefault(q => q.AnsweredAt is null) is { } open)
                (IsWaiting, WaitingText) = (true, Localizer.Format(Strings.WaitingBanner, open.Text));
            foreach (var note in _claims.ListNotes(plan.Id)) Notes.Add(HistoryFormatter.Note(note));
            ClaimText = plan.Claim is { } claim ? HistoryFormatter.Claim(claim) : null;
            // What is already known stays on screen while Git is asked again.
            if (_commit is { } known && known.Id == plan.Id && known.ClaimedAt == plan.Claim?.ClaimedAt) ShowCommit(known.Commit);
            else _commit = null;
            CommitLookup = ShowCommitAsync(plan);
            if (_conflict is { } shared && shared.Id == plan.Id && shared.ClaimedAt == plan.Claim?.ClaimedAt) ConflictText = shared.Text;
            else _conflict = null;
            ConflictLookup = ShowConflictsAsync(plan);
            Relations.Show(detail, _all);
            IsLost = plan.Source == PlanSource.File && plan.Availability == Availability.Missing;
            OutdatedText = OutdatedFor(plan.Id);
            foreach (var candidate in _plans.RelinkCandidates(plan.Id))
                RelinkTargets.Add(new(candidate.Id, $"{candidate.Path} · {candidate.Title}"));
            ShowAccesses(detail.Accesses);
            LoadChanges(plan.Id);
            ShowVerify(detail.Verify);
        });
    }

    // A text that opens with its own title needs no second one above it.
    private static bool ShowsTitle(string markdown, string title) =>
        markdown.Split('\n').Any(line => line.StartsWith("# ", StringComparison.Ordinal) && line[2..].Trim() == title);

    private string? OutdatedFor(string id)
    {
        if (_judged.GetValueOrDefault(id) is not { MayBeOutdated: true } staleness) return null;
        var lines = new List<string>
        {
            Localizer.Format(Strings.OutdatedDetail, staleness.Missing, staleness.Referenced, staleness.Changed),
        };
        if (staleness.MissingPaths.Count > 0) lines.Add(Localizer.Format(Strings.OutdatedMissing, string.Join(", ", staleness.MissingPaths)));
        if (staleness.ChangedPaths.Count > 0) lines.Add(Localizer.Format(Strings.OutdatedChanged, string.Join(", ", staleness.ChangedPaths)));
        return string.Join('\n', lines);
    }

    private void ShowVerify(PlanVerify verify)
    {
        VerifyCommandText = verify.Command;
        var last = verify.Last;
        VerifyOutputText = last?.OutputTail ?? "";
        // The output of a failed run is what is needed next; a passed one is there on demand.
        if (_outputFor != (last?.At ?? "")) ShowVerifyOutput = last is { Passed: false };
        _outputFor = last?.At ?? "";
        if (last is null)
        {
            VerifyResultText = Strings.VerifyNotRun;
            return;
        }
        var exit = last.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? Strings.VerifyNoExit;
        var seconds = (last.DurationMs / 1000.0).ToString("0.0", Localizer.Instance.Culture);
        var line = Localizer.Format(last.Passed ? Strings.VerifyPassedLine : Strings.VerifyFailedLine,
            HistoryFormatter.Date(last.At), seconds, exit);
        VerifyResultText = verify.Stale ? $"{line}\n{Strings.VerifyStale}" : line;
    }

    /// <summary>Runs the command the user confirmed for a plan, off the UI thread. Nothing runs when the plan has another one by now.</summary>
    public async Task RunVerifyAsync(string id, string confirmed)
    {
        if (_verify is null || IsVerifying) return;
        IsVerifying = true;
        try
        {
            var run = await Task.Run(() => _verify.Run(id, confirmed: confirmed));
            Message = Localizer.Format(run.Passed ? Strings.VerifyPassedMessage : Strings.VerifyFailedMessage, id);
        }
        catch (Exception e) when (IsCatalogError(e))
        {
            Message = Describe(e);
        }
        finally
        {
            IsVerifying = false;
        }
        Reload();
        if (Selected?.Id == id) ShowDetail();
    }

    private async Task ShowCommitAsync(PlanSummary plan)
    {
        if (plan.Claim is not { } claim) return;
        try
        {
            var commit = await Task.Run(() => _commits.LastCommit(plan));
            // Another plan or claim may be showing by now.
            if (Selected?.Plan is not { } shown || shown.Id != plan.Id || shown.Claim?.ClaimedAt != claim.ClaimedAt) return;
            _commit = (plan.Id, claim.ClaimedAt, commit, DateTime.UtcNow);
            ShowCommit(commit);
        }
        catch (Exception e) when (IsCatalogError(e))
        {
            Message = e.Message;
        }
    }

    private async Task ShowConflictsAsync(PlanSummary plan)
    {
        if (_conflicts is null) return;
        try
        {
            IReadOnlyList<PlanConflict> found = plan.Claim is null ? [] : await Task.Run(() => _conflicts.ForPlan(plan.Id));
            // Another plan may be showing by now.
            if (Selected?.Plan is not { } shown || shown.Id != plan.Id || shown.Claim?.ClaimedAt != plan.Claim?.ClaimedAt) return;
            ConflictText = found.Count == 0 ? null : string.Join(Environment.NewLine, found.Select(HistoryFormatter.Conflict));
            _conflict = (plan.Id, plan.Claim?.ClaimedAt, ConflictText);
        }
        catch (Exception e) when (IsCatalogError(e))
        {
            Message = e.Message;
        }
    }

    private void ShowCommit(ClaimCommit? commit)
    {
        IsQuiet = commit?.IsQuiet == true;
        CommitText = commit is null ? null : HistoryFormatter.Commit(commit);
    }

    [ObservableProperty] public partial int MissingCount { get; set; }

    [RelayCommand]
    private void ApplyStatus(string status)
    {
        // Pressing the current status again changes nothing and keeps the typed note.
        if (Selected is not { } row || row.Plan.Status == status) return;
        Try(() =>
        {
            _plans.SetStatus(row.Plan.Id, status, row.Plan.Revision, string.IsNullOrWhiteSpace(Note) ? null : Note.Trim());
            Note = "";
            Message = $"{row.Plan.Id}: {Localizer.Status(status)}";
        });
        Reload();
    }

    /// <summary>Marks several plans at once, for older files that carry no status.</summary>
    public void SetMany(IReadOnlyList<PlanRow> rows, string status)
    {
        Message = "";
        var done = 0;
        foreach (var row in rows)
            Try(() =>
            {
                _plans.SetStatus(row.Plan.Id, status, row.Plan.Revision);
                done++;
            });
        var marked = Localizer.Format(Strings.ManyMarked, done, Localizer.Status(status));
        Message = done == rows.Count ? marked : $"{marked}  ·  {Message}";
        Reload();
    }

    public void SetPriorityMany(IReadOnlyList<PlanRow> rows, string priority)
    {
        Message = "";
        foreach (var row in rows)
            Try(() => _relations.SetPriority(row.Plan.Id, priority));
        Reload();
    }

    /// <summary>Deletes plans the user has confirmed and opens the one that takes their place in the list.</summary>
    public void Delete(IReadOnlyList<PlanRow> rows)
    {
        Message = "";
        var next = Rows.Skip(Rows.IndexOf(rows[0])).Concat(Rows.Reverse()).FirstOrDefault(r => !rows.Contains(r))?.Id;
        var done = new List<string>();
        foreach (var row in rows)
            if (Try(() => _plans.DeletePlan(row.Id)))
                done.Add(row.Id);
        if (done.Count > 0)
        {
            var deleted = Localizer.Format(Strings.Deleted, string.Join(", ", done));
            Message = done.Count == rows.Count ? deleted : $"{deleted}  ·  {Message}";
        }
        Reload();
        Selected ??= Rows.FirstOrDefault(r => r.Id == next);
    }

    [RelayCommand]
    private void Relink()
    {
        if (Selected is not { } row || RelinkTarget?.Value is not { } found) return;
        Try(() => _plans.Relink(row.Plan.Id, found));
        Reload();
        // The plan has left the list of missing files.
        Reveal(row.Plan.Id);
    }

    [RelayCommand]
    private void ReleaseClaim()
    {
        if (Selected is not { } row) return;
        Try(() => _claims.ForceRelease(row.Plan.Id));
        Reload();
    }

    [RelayCommand]
    private void AnswerQuestion()
    {
        if (Selected is not { } row || string.IsNullOrWhiteSpace(AnswerText)) return;
        if (Try(() => _questions.Answer(row.Plan.Id, AnswerText.Trim(), null, "user"))) AnswerText = "";
        Reload();
    }

    [RelayCommand]
    private void UseSourceStatus()
    {
        if (Selected is not { } row) return;
        Try(() => _plans.UseSourceStatus(row.Plan.Id));
        Reload();
    }

    public async Task ScanAsync(IReadOnlyList<string>? folders = null)
    {
        if (IsScanning) return;
        IsScanning = true;
        // The first scan finds what changed while the app was closed, which is not news.
        _catchingUp = !_scannedOnce;
        _scannedOnce = true;
        try
        {
            var targets = folders ?? _repositories.Roots();
            var reports = await Task.Run(() => targets.Select(f => folders is null ? _scans.Rescan(f) : _scans.Scan(f)).ToList());
            var issues = reports.SelectMany(r => r.Issues).ToList();
            ShowScan(issues);
        }
        catch (Exception e) when (IsCatalogError(e))
        {
            Message = e.Message;
        }
        finally
        {
            IsScanning = false;
        }
        ReloadIfChanged();
        _catchingUp = false;
    }

    private DateTime? _scannedAt;

    [ObservableProperty] public partial string LastScanText { get; set; } = "";

    public void ShowScan(IReadOnlyList<string> issues)
    {
        _scannedAt = DateTime.Now;
        UpdateLastScanText();
        Message = issues.Count == 0 ? "" : Localizer.Format(Strings.Warnings, issues.Count, issues[0]);
    }

    private void UpdateLastScanText() => LastScanText = _scannedAt is { } at
        ? Localizer.Format(Strings.LastScan, at.ToString("HH:mm", Strings.Culture))
        : "";

    public void RemoveFolder(string path)
    {
        Try(() => _repositories.RemoveRoot(path));
        Reload();
    }

    public bool CreatePlan(string title, string markdown, long? repoId) => Try(() =>
    {
        var plan = _plans.SavePlan(title, markdown, repoId);
        Reload();
        ShowArchived = false;
        if (Rows.FirstOrDefault(r => r.Plan.Id == plan.Id) is { } row) Selected = row;
        else Reveal(plan.Id);
        Message = Localizer.Format(Strings.Created, plan.Id);
    });

    /// <summary>The open plan's text for editing. Null for a file plan, which is edited in its file.</summary>
    public PlanEditViewModel? StartEdit()
    {
        if (Selected is not { Plan.Source: PlanSource.App } row) return null;
        PlanEditViewModel? edit = null;
        Try(() => edit = new PlanEditViewModel(_plans, row.Id));
        return edit;
    }

    /// <summary>Open plans that resemble a plan about to be saved. Empty when the catalog cannot be read.</summary>
    public IReadOnlyList<SimilarPlan> FindSimilar(string title, string markdown, long? repoId)
    {
        try
        {
            return _plans.FindSimilar(title, markdown, repoId);
        }
        catch (Exception e) when (IsCatalogError(e))
        {
            return [];
        }
    }

    /// <summary>Filters the list to one repository; null shows every repository.</summary>
    public void ShowRepository(long? repoId)
    {
        Reload();
        foreach (var counter in Counters) counter.IsSelected = counter == Counters[0];
        Search = "";
        ShowMissing = false;
        ShowArchived = false;
        HighOnly = false;
        WaitingOnly = false;
        SelectedGroup = Groups.FirstOrDefault();
        SelectedTag = Tags.FirstOrDefault();
        SelectedRepo = Repos.FirstOrDefault(r => r.Id == repoId) ?? Repos.FirstOrDefault();
        ApplyFilter();
    }

    /// <summary>Clears the filters and selects a plan chosen elsewhere.</summary>
    public void Reveal(string id)
    {
        Reload();
        foreach (var counter in Counters) counter.IsSelected = counter == Counters[0];
        Search = "";
        HighOnly = false;
        WaitingOnly = false;
        ShowMissing = _all.Any(p => p.Id == id && p.Availability == Availability.Missing);
        ShowArchived = !ShowMissing && _all.Any(p => p.Id == id && p.Archived);
        SelectedRepo = Repos.FirstOrDefault();
        SelectedGroup = Groups.FirstOrDefault();
        SelectedTag = Tags.FirstOrDefault();
        ApplyFilter();
        Selected = Rows.FirstOrDefault(r => r.Id == id);
        if (Selected is null) Message = Localizer.Format(Strings.NoSuchPlan, id);
    }

    public string? SelectedSourceFile() => Selected is { } row ? _plans.SourceFile(row.Plan.Id) : null;

    private bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (IsCatalogError(e))
        {
            Message = Describe(e);
            return false;
        }
    }

    private static string Describe(Exception e) =>
        e is PlanstashException { Code: "conflict" } ? Strings.ChangedMeanwhile : e.Message;

    internal static bool IsCatalogError(Exception e) =>
        e is PlanstashException or DbException or DbUpdateException or IOException or UnauthorizedAccessException;
}
