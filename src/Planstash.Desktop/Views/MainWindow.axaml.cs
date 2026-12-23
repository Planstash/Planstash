using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class MainWindow : Window
{
    private readonly HotkeyViewModel _hotkey;
    private readonly CommandLineViewModel _commandLine;
    private readonly AutoStartViewModel _autoStart;
    private readonly MainViewModel _model;
    private readonly DispatcherTimer _poll;
    private readonly Func<IRootWatcher> _createWatcher;
    private readonly IShellService _shell;
    private readonly IAgentConfigProvider _agentConfig;
    private readonly AgentsViewModel _agents;
    private readonly ProfilesViewModel _profiles;
    private readonly BackupsViewModel _backups;
    private readonly Func<string, PreviewWindow> _createPreview;
    private readonly Func<TriageWindow> _createTriage;
    private readonly UpdatesViewModel _updates;
    private readonly Func<Action<string>, Action<long?>, ActivityWindow> _createActivity;
    private ActivityWindow? _activity;
    private readonly Func<Action<string>, GraphWindow> _createGraph;
    private readonly Func<string, SplitWindow> _createSplit;
    private GraphWindow? _graph;
    private IRootWatcher? _watcher;
    private string? _shown;
    private DateTime _lastScan = DateTime.MinValue;

    public MainWindow(
        MainViewModel model, Func<IRootWatcher> createWatcher, IShellService shell, IAgentConfigProvider agentConfig,
        AgentsViewModel agents, Func<Action<string>, Action<long?>, ActivityWindow> createActivity, BackupsViewModel backups,
        Func<string, PreviewWindow> createPreview, Func<TriageWindow> createTriage, UpdatesViewModel updates,
        HotkeyViewModel hotkey, CommandLineViewModel commandLine, AutoStartViewModel autoStart,
        Func<Action<string>, GraphWindow> createGraph, ProfilesViewModel profiles, Func<string, SplitWindow> createSplit)
    {
        _createGraph = createGraph;
        _createSplit = createSplit;
        _hotkey = hotkey;
        _commandLine = commandLine;
        _autoStart = autoStart;
        _updates = updates;
        _createTriage = createTriage;
        _createPreview = createPreview;
        _backups = backups;
        _agents = agents;
        _profiles = profiles;
        _createActivity = createActivity;
        _model = model;
        _createWatcher = createWatcher;
        _shell = shell;
        _agentConfig = agentConfig;
        InitializeComponent();
        UpdateBanner.DataContext = updates;
        DataContext = model;
        // The banner shows only when there is something to say.
        UpdateBanner.IsVisible = updates.Banner is not null;
        updates.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UpdatesViewModel.Banner)) UpdateBanner.IsVisible = updates.Banner is not null;
        };
        var checks = new DispatcherTimer(TimeSpan.FromHours(1), DispatcherPriority.Background,
            async (_, _) => await updates.CheckIfDueAsync(atStartup: false));
        checks.Start();
        Opened += async (_, _) => await CheckForUpdateOnce();
        Closed += (_, _) => checks.Stop();

        var marked = new HashSet<string>();
        model.RowsReplacing += () => marked = PlanList.SelectedItems!.OfType<PlanRow>().Select(r => r.Id).ToHashSet();
        model.RowsReplaced += () =>
        {
            foreach (var row in model.Rows.Where(r => marked.Contains(r.Id) && !PlanList.SelectedItems!.Contains(r)))
                PlanList.SelectedItems!.Add(row);
        };

        _poll = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => _model.ReloadIfChanged());
        _poll.Start();
        WatchFolders();
        EmptyConfig.Text = agentConfig.Codex();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.AutoScan)) WatchFolders();
            if (e.PropertyName == nameof(MainViewModel.Selected) && model.Selected is { } row && row.Id != _shown)
            {
                _shown = row.Id;
                DetailScroll.Offset = default;
            }
        };
        var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.OemComma || e.KeyModifiers != command) return;
            e.Handled = true;
            OpenSettings(this, new RoutedEventArgs());
        };

        LogTabs.AddHandler(PointerPressedEvent, OpenLogTab, RoutingStrategies.Tunnel);

        Activated += async (_, _) => await RescanIfStale();
        Closed += (_, _) =>
        {
            _poll.Stop();
            _watcher?.Dispose();
        };
    }

    // The open tab's own header closes the panel again.
    private void OpenLogTab(object? sender, PointerPressedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<TabItem>(includeSelf: true) is { } tab) _model.ShowLog = !_model.ShowLog || !tab.IsSelected;
    }

    private bool _checkedForUpdate;

    private async Task CheckForUpdateOnce()
    {
        if (_checkedForUpdate) return;
        _checkedForUpdate = true;
        await _updates.CheckIfDueAsync(atStartup: true);
    }

    /// <summary>What opening the window would have started, when the app begins behind the tray icon.</summary>
    public async Task StartHidden()
    {
        await RescanIfStale();
        await CheckForUpdateOnce();
    }

    private void WatchFolders()
    {
        if (!_model.AutoScan)
        {
            _watcher?.Dispose();
            _watcher = null;
            return;
        }
        if (_watcher is null)
        {
            _watcher = _createWatcher();
            _watcher.Scanned += report => Dispatcher.UIThread.Post(() =>
            {
                if (!report.Completed || report.Added + report.Updated + report.Moved + report.Missing == 0) return;
                _model.ShowScan(report.Issues);
                _model.ReloadIfChanged();
            });
        }
        _watcher.Sync();
    }

    private async Task RescanIfStale()
    {
        if (!_model.AutoScan || DateTime.UtcNow - _lastScan < TimeSpan.FromSeconds(15)) return;
        _lastScan = DateTime.UtcNow;
        await _model.ScanAsync();
        _watcher?.Sync();
    }

    private async void AddFolder(object? sender, RoutedEventArgs e) => await PickFolder(this);

    /// <summary>Asks for a folder on behalf of <paramref name="owner"/>, previews it and starts tracking it.</summary>
    public async Task PickFolder(TopLevel owner)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Strings.ChooseFolder,
            AllowMultiple = false,
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path) return;
        await ReviewFolder(owner, path);
    }

    /// <summary>Shows what the folder holds and, on confirmation, scans it with the chosen rules.</summary>
    public async Task ReviewFolder(TopLevel owner, string path)
    {
        if (owner is not Window window || !await _createPreview(path).ShowDialog<bool>(window)) return;
        await _model.ScanAsync([path]);
        _watcher?.Sync();
    }

    public void RemoveFolder(string path)
    {
        _model.RemoveFolder(path);
        _watcher?.Sync();
    }

    /// <summary>A restore can bring back other folders and plans than the ones shown.</summary>
    public void AfterRestore()
    {
        _model.ReloadIfChanged();
        _watcher?.Sync();
    }

    private async void OpenSettings(object? sender, RoutedEventArgs e)
    {
        if (OwnedWindows.OfType<SettingsWindow>().Any()) return;
        await new SettingsWindow(this, _model, _shell, _agentConfig, _agents, _backups, _updates, _hotkey, _commandLine, _autoStart, _profiles).ShowDialog(this);
    }

    private void OpenRelease(object? sender, RoutedEventArgs e)
    {
        if (_updates.Available is { } update) _shell.OpenUrl(new Uri(update.Url));
    }

    private async void OpenTriage(object? sender, RoutedEventArgs e)
    {
        await _createTriage().ShowDialog(this);
        _model.ReloadIfChanged();
    }

    private async void OpenSplit(object? sender, RoutedEventArgs e)
    {
        if (_model.Selected is not { } row) return;
        await _createSplit(row.Plan.Id).ShowDialog(this);
        _model.ReloadIfChanged();
    }

    private void OpenActivity(object? sender, RoutedEventArgs e)
    {
        if (_activity is not null)
        {
            _activity.Activate();
            return;
        }
        _activity = _createActivity(
            id =>
            {
                _model.Reveal(id);
                Activate();
            },
            repository =>
            {
                _model.ShowRepository(repository);
                Activate();
            });
        _activity.Closed += (_, _) => _activity = null;
        _activity.Show(this);
    }

    private void OpenGraph(object? sender, RoutedEventArgs e)
    {
        if (_graph is null)
        {
            _graph = _createGraph(id =>
            {
                _model.Reveal(id);
                Activate();
            });
            _graph.Closed += (_, _) => _graph = null;
            _graph.Show(this);
        }
        _graph.Activate();
        // A group chosen in the sidebar is more specific than a repository.
        var group = _model.SelectedGroup?.Name;
        _graph.Model.Show(group, group is null ? _model.SelectedRepo?.Id : null);
    }

    private async void CopyConfig(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(EmptyConfig.Text ?? "");
    }

    private async void ScanNow(object? sender, RoutedEventArgs e)
    {
        await _model.ScanAsync();
        _watcher?.Sync();
    }

    private void OpenRelated(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id }) _model.Reveal(id);
    }

    private void MarkSelected(object? sender, RoutedEventArgs e)
    {
        var rows = PlanList.SelectedItems!.OfType<PlanRow>().ToList();
        if (rows.Count > 0 && sender is MenuItem { Tag: string status }) _model.SetMany(rows, status);
    }

    private void PrioritizeSelected(object? sender, RoutedEventArgs e)
    {
        var rows = PlanList.SelectedItems!.OfType<PlanRow>().ToList();
        if (rows.Count > 0 && sender is MenuItem { Tag: string priority }) _model.SetPriorityMany(rows, priority);
    }

    /// <summary>Runs the verify command only after the user has seen exactly what it runs.</summary>
    private async void RunVerify(object? sender, RoutedEventArgs e)
    {
        if (_model.Selected is not { } row || _model.VerifyCommandText is not { } command
            || !await ConfirmDialog.Show(this, Strings.VerifyConfirmTitle, command, Strings.VerifyConfirmBody, Strings.VerifyRun)) return;
        await _model.RunVerifyAsync(row.Id, command);
    }

    private void OpenSource(object? sender, RoutedEventArgs e)
    {
        if (_model.SelectedSourceFile() is not { } path)
        {
            _model.Message = Strings.NoFileToOpen;
            return;
        }
        // Only a scanned .md file inside its repository reaches this point.
        _shell.OpenFile(path);
    }

    private async void EditPlan(object? sender, RoutedEventArgs e)
    {
        if (_model.StartEdit() is not { } edit) return;
        await new EditPlanWindow(edit).ShowDialog(this);
        _model.ReloadIfChanged();
    }

    private async void DeleteOpen(object? sender, RoutedEventArgs e)
    {
        if (_model.Selected is { } row) await Delete([row]);
    }

    private async void DeleteSelected(object? sender, RoutedEventArgs e) => await Delete(PlanList.SelectedItems!.OfType<PlanRow>().ToList());

    private async Task Delete(List<PlanRow> rows)
    {
        if (rows.Count == 0 || !rows.All(r => r.Plan.CanDelete)) return;
        if (rows.FirstOrDefault(r => r.Plan.Claim is { IsStale: false }) is { } held)
        {
            _model.Message = Localizer.Format(Strings.DeleteClaimed, held.Id);
            return;
        }
        const int Listed = 8;
        var names = string.Join('\n', rows.Take(Listed).Select(r => $"{r.Id}  {r.Title}")) + (rows.Count > Listed ? $"\n+{rows.Count - Listed}" : "");
        if (await ConfirmDialog.Show(this, rows.Count == 1 ? Strings.DeleteTitle : Strings.DeleteManyTitle, names,
                Strings.DeleteBody, Strings.Delete.TrimEnd('…')))
            _model.Delete(rows);
    }

    private void PlanMenuOpening(object? sender, CancelEventArgs e)
    {
        var rows = PlanList.SelectedItems!.OfType<PlanRow>().ToList();
        DeleteItem.IsEnabled = rows.Count > 0 && rows.All(r => r.Plan.CanDelete);
    }

    private async void Export(object? sender, RoutedEventArgs e)
    {
        if (_model.Selected is not { } row) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Strings.SaveAsMarkdown.TrimEnd('…'),
            SuggestedFileName = $"{row.Plan.Id}.md",
            DefaultExtension = "md",
        });
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(_model.Markdown);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _model.Message = error.Message;
        }
    }

    private async void NewPlan(object? sender, RoutedEventArgs e) => await new NewPlanWindow(_model).ShowDialog(this);
}
