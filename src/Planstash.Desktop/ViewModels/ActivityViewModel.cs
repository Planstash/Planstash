using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;
using Planstash.Core.Services;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop.ViewModels;

public sealed partial class ActivityViewModel(IActivityService activity, IAgentScorecard scorecard, IConflictService conflicts, DecisionsViewModel decisions,
    IStandupService standup) : ObservableObject
{
    private const int PageSize = 50;
    private const double ChartHeight = 120;

    private IReadOnlyList<ActivityEntry> _entries = [];
    private int _visible = PageSize;
    private bool _loading;

    public ObservableCollection<RepositoryStatusRow> Repositories { get; } = [];
    public ObservableCollection<FilterOption> Periods { get; } = [];
    public ObservableCollection<DayBar> Days { get; } = [];
    public ObservableCollection<ActorRow> Actors { get; } = [];
    public ObservableCollection<StuckRow> Stuck { get; } = [];
    public ObservableCollection<AgentScoreRow> Scorecard { get; } = [];
    public ObservableCollection<FilterOption> Agents { get; } = [];
    public ObservableCollection<FilterOption> Repos { get; } = [];
    public ObservableCollection<FilterOption> Kinds { get; } = [];
    public ObservableCollection<FeedRow> Feed { get; } = [];

    public DecisionsViewModel Decisions { get; } = decisions;

    [ObservableProperty] public partial FilterOption? Period { get; set; }
    [ObservableProperty] public partial FilterOption? Agent { get; set; }
    [ObservableProperty] public partial FilterOption? Repo { get; set; }
    [ObservableProperty] public partial FilterOption? Kind { get; set; }
    [ObservableProperty] public partial bool IncludeReads { get; set; }
    [ObservableProperty] public partial int Opened { get; set; }
    [ObservableProperty] public partial int Closed { get; set; }
    [ObservableProperty] public partial int InProgress { get; set; }
    [ObservableProperty] public partial int StuckCount { get; set; }
    [ObservableProperty] public partial bool HasMore { get; set; }
    [ObservableProperty] public partial bool HasNoFeed { get; set; }
    [ObservableProperty] public partial bool HasNoScorecard { get; set; }
    [ObservableProperty] public partial int Peak { get; set; }

    partial void OnPeriodChanged(FilterOption? value) => Summarize();
    partial void OnAgentChanged(FilterOption? value) => Restart();
    partial void OnRepoChanged(FilterOption? value) => Restart();
    partial void OnKindChanged(FilterOption? value) => Restart();
    partial void OnIncludeReadsChanged(bool value) => Refresh();

    /// <summary>Reloads figures and the list, keeping the chosen filters. Also used after a language change.</summary>
    public void Refresh()
    {
        _loading = true;
        var period = Period?.Value ?? "7";
        Fill(Periods, [new("1", Strings.PeriodToday), new("7", Strings.PeriodWeek), new("30", Strings.PeriodMonth)]);
        Period = Periods.First(p => p.Value == period);

        _entries = activity.Recent(IncludeReads, 2000);

        var agent = Agent?.Value;
        Fill(Agents, _entries.Select(e => HistoryFormatter.Actor(e.Actor)).Distinct().Order()
            .Select(name => new FilterOption(name, name)).Prepend(new(null, Strings.AllAgents)));
        Agent = Agents.FirstOrDefault(o => o.Value == agent) ?? Agents[0];

        var repo = Repo?.Value;
        Fill(Repos, _entries.Select(e => e.Repo).OfType<string>().Distinct().Order()
            .Select(name => new FilterOption(name, name)).Prepend(new(null, Strings.AllRepositories)));
        Repo = Repos.FirstOrDefault(o => o.Value == repo) ?? Repos[0];

        var kind = Kind?.Value;
        Fill(Kinds, [new(null, Strings.AllActions), new(ActivityKind.Status, Strings.KindStatus),
            new(ActivityKind.Note, Strings.KindNote), new(ActivityKind.Claim, Strings.KindClaim)]);
        Kind = Kinds.FirstOrDefault(o => o.Value == kind) ?? Kinds[0];
        _loading = false;

        var overlaps = conflicts.Overlaps().GroupBy(o => o.RepoId).ToDictionary(g => g.Key, g => g.Count());
        Fill(Repositories, activity.Repositories().Select(r => new RepositoryStatusRow(r,
            r.RepoId is { } repo ? overlaps.GetValueOrDefault(repo) : 0)));
        Summarize();
        Filter();
        Decisions.Refresh();
    }

    /// <summary>The standup for the selected period, as Markdown.</summary>
    public string StandupMarkdown()
    {
        var days = int.Parse(Period?.Value ?? "7", System.Globalization.CultureInfo.InvariantCulture);
        return StandupFormatter.Markdown(standup.Report(StandupWindow.StartOfDays(days, DateTimeOffset.Now)));
    }

    [RelayCommand]
    private void ShowMore()
    {
        _visible += PageSize;
        Filter();
    }

    private void Restart()
    {
        _visible = PageSize;
        Filter();
    }

    private void Summarize()
    {
        if (_loading || Period?.Value is not { } days) return;
        var summary = activity.Summarize(int.Parse(days, System.Globalization.CultureInfo.InvariantCulture));
        (Opened, Closed, InProgress, StuckCount) = (summary.Opened, summary.Closed, summary.InProgress, summary.Stuck.Count);

        var top = Math.Max(1, summary.Daily.Max(d => Math.Max(d.Opened, d.Closed)));
        Fill(Days, summary.Daily.Select(d => new DayBar(
            d.Day.ToString("dd", Strings.Culture),
            Localizer.Format(Strings.DayTooltip, d.Day.ToString("d MMM", Strings.Culture), d.Opened, d.Closed),
            ChartHeight * d.Opened / top,
            ChartHeight * d.Closed / top)));
        // Several client names can stand for one agent.
        Peak = top;
        var actors = summary.Actors.GroupBy(a => HistoryFormatter.Actor(a.Actor))
            .Select(g => (Name: g.Key, Actions: g.Sum(a => a.Actions), Closed: g.Sum(a => a.Closed)))
            .OrderByDescending(a => a.Actions)
            .ToList();
        var busiest = actors.Count == 0 ? 1 : actors[0].Actions;
        Fill(Actors, actors.Select(a => new ActorRow(a.Name, a.Actions, a.Closed, busiest)));
        Fill(Stuck, summary.Stuck.Select(s => new StuckRow(s.Plan.Id, s.Plan.Title,
            Localizer.Format(s.HasStaleClaim ? Strings.StuckClaim : Strings.StuckIdle, HistoryFormatter.Date(s.LastActivityAt)))));

        var scores = scorecard.Scorecard(int.Parse(days, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Fill(Scorecard, scores.Select(s => ScoreRow(s)));
        HasNoScorecard = scores.Count == 0;
    }

    // Several client names can stand for one agent, but each keeps its own row here.
    private static AgentScoreRow ScoreRow(AgentScore s) => new(HistoryFormatter.Actor(s.Agent), s.PlansClosed,
        s.ClosuresReopened, s.ReopenRate is { } rate ? $"{Math.Round(rate * 100).ToString("0", Strings.Culture)}%" : "-",
        s.HandoffsReleased, s.ShortHandoffs, s.StaleClaims,
        s.MedianClaimToClose is { } median ? Duration(median) : "-");

    private static string Duration(TimeSpan span)
    {
        if (span.TotalHours < 1) return Localizer.Format(Strings.DurationMinutes, Math.Max(1, Math.Round(span.TotalMinutes)));
        if (span.TotalDays < 2) return Localizer.Format(Strings.DurationHours, span.TotalHours.ToString("0.#", Strings.Culture));
        return Localizer.Format(Strings.DurationDays, span.TotalDays.ToString("0.#", Strings.Culture));
    }

    private void Filter()
    {
        if (_loading) return;
        var matching = _entries.Where(e =>
                (Agent?.Value is not { } agent || HistoryFormatter.Actor(e.Actor) == agent)
                && (Repo?.Value is not { } repo || e.Repo == repo)
                && (Kind?.Value is not { } kind || e.Kind == kind))
            .ToList();
        string? previous = null;
        Fill(Feed, matching.Take(_visible).Select(e =>
        {
            var day = HistoryFormatter.Day(e.At);
            var row = Row(e, day == previous ? null : day);
            previous = day;
            return row;
        }).ToList());
        HasNoFeed = matching.Count == 0;
        HasMore = matching.Count > _visible;
    }

    private static FeedRow Row(ActivityEntry e, string? day)
    {
        var who = HistoryFormatter.Actor(e.Actor);
        var what = e.Kind switch
        {
            ActivityKind.Status => HistoryFormatter.Event(new PlanEvent(e.At, e.From, e.To!, e.Actor, e.Detail)).Text,
            ActivityKind.Note => HistoryFormatter.Note(new PlanNote(e.At, e.Actor, null, e.To!, e.Detail!, null, null)).Text.ReplaceLineEndings(": "),
            ActivityKind.Claim => Localizer.Format(Strings.ClaimedBy, who, e.Detail ?? ""),
            ActivityKind.Read => Localizer.Format(Strings.Read, who),
            _ => Strings.FoundFile,
        };
        var plan = $"{e.PlanId} · {e.PlanTitle}{(e.Repo is null ? "" : $" · {e.Repo}")}{(e.IsHidden ? $" · {Strings.RemovedFolder}" : "")}";
        return new(e.PlanId, HistoryFormatter.Time(e.At), what, plan, !e.IsHidden, e.Kind, day);
    }

    private static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        var next = items.ToList();
        if (next.SequenceEqual(target)) return;
        target.Clear();
        foreach (var item in next) target.Add(item);
    }
}
