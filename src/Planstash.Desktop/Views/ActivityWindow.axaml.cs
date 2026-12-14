using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class ActivityWindow : Window
{
    private readonly ActivityViewModel _model;
    private readonly Action<string> _openPlan;
    private readonly Action<long?> _openRepository;
    private long _sequence;

    public ActivityWindow(
        ActivityViewModel model, IRepositoryService repositories, Action<string> openPlan, Action<long?> openRepository)
    {
        _openRepository = openRepository;
        _model = model;
        _openPlan = openPlan;
        DataContext = model;
        InitializeComponent();
        _sequence = repositories.ChangeSequence();
        model.Refresh();

        var poll = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (_, _) =>
        {
            var sequence = repositories.ChangeSequence();
            if (sequence == _sequence) return;
            _sequence = sequence;
            model.Refresh();
        });
        poll.Start();
        Localizer.Instance.PropertyChanged += OnLanguageChanged;
        Activated += (_, _) => model.Refresh();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Closed += (_, _) =>
        {
            poll.Stop();
            Localizer.Instance.PropertyChanged -= OnLanguageChanged;
        };
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Localizer.Culture)) _model.Refresh();
    }

    private async void CopyStandup(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(_model.StandupMarkdown());
    }

    private void OpenRepository(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: RepositoryStatusRow row }) _openRepository(row.Status.RepoId);
    }

    private void OpenStuck(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: StuckRow row }) _openPlan(row.PlanId);
    }

    private void OpenRow(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: FeedRow row }) _openPlan(row.PlanId);
    }

    private void OpenDecision(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: DecisionRow row }) _openPlan(row.PlanId);
    }

    private void ToggleSuperseded(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: DecisionRow row }) _model.Decisions.Toggle(row);
    }

    private void OpenSelected(object? sender, TappedEventArgs e)
    {
        if (FeedList.SelectedItem is FeedRow { CanOpen: true } row) _openPlan(row.PlanId);
    }
}
