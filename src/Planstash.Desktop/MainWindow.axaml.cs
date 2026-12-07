using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Planstash.Core;

namespace Planstash.Desktop;

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly DispatcherTimer _poll;
    private readonly RootWatcher _watcher;
    private DateTime _lastScan = DateTime.MinValue;

    public MainWindow() : this(new MainViewModel(new Catalog(), Settings.Default())) { }

    public MainWindow(MainViewModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();

        _poll = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => _model.ReloadIfChanged());
        _poll.Start();
        _watcher = new RootWatcher(model.Catalog);
        _watcher.Scanned += report => Dispatcher.UIThread.Post(() =>
        {
            if (!report.Completed || report.Added + report.Updated + report.Moved + report.Missing == 0) return;
            _model.ShowScan(report.Issues);
            _model.ReloadIfChanged();
        });
        _watcher.Sync();

        Activated += async (_, _) => await RescanIfStale();
        Closed += (_, _) =>
        {
            _poll.Stop();
            _watcher.Dispose();
        };
    }

    private async Task RescanIfStale()
    {
        if (DateTime.UtcNow - _lastScan < TimeSpan.FromSeconds(15)) return;
        _lastScan = DateTime.UtcNow;
        await _model.ScanAsync();
        _watcher.Sync();
    }

    private async void AddFolder(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = _model.T.ChooseFolder,
            AllowMultiple = false,
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path) return;
        await _model.ScanAsync([path]);
        _watcher.Sync();
    }

    private async void ScanNow(object? sender, RoutedEventArgs e)
    {
        await _model.ScanAsync();
        _watcher.Sync();
    }

    private void MarkSelected(object? sender, RoutedEventArgs e)
    {
        var rows = PlanList.SelectedItems!.OfType<PlanRow>().ToList();
        if (rows.Count > 0 && sender is MenuItem { Tag: string status }) _model.SetMany(rows, status);
    }

    private void OpenSource(object? sender, RoutedEventArgs e)
    {
        if (_model.SelectedSourceFile() is not { } path)
        {
            _model.Message = _model.T.NoFileToOpen;
            return;
        }
        // Only a scanned .md file inside its repository reaches this point.
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private async void Export(object? sender, RoutedEventArgs e)
    {
        if (_model.Selected is not { } row) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = _model.T.SaveAsMarkdown.TrimEnd('…'),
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

    private async void NewPlan(object? sender, RoutedEventArgs e)
    {
        var title = new TextBox { PlaceholderText = _model.T.Title };
        var body = new TextBox { PlaceholderText = "Markdown", AcceptsReturn = true, Height = 300 };
        var save = new Button { Content = _model.T.Save, HorizontalAlignment = HorizontalAlignment.Right };
        var dialog = new Window
        {
            Title = _model.T.NewPlan.TrimEnd('…'),
            Width = 560,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 10, Children = { title, body, save } },
        };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(title.Text)) return;
            _model.CreatePlan(title.Text, body.Text ?? "");
            dialog.Close();
        };
        await dialog.ShowDialog(this);
    }
}
