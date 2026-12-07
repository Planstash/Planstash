using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Planstash.Desktop.Resources;

namespace Planstash.Desktop;

public sealed partial class SettingsWindow : Window
{
    private readonly MainWindow _owner;
    private readonly MainViewModel _model;

    public SettingsWindow() : this(new MainWindow(), new MainViewModel(new Core.Catalog())) { }

    public SettingsWindow(MainWindow owner, MainViewModel model)
    {
        _owner = owner;
        _model = model;
        DataContext = model;
        InitializeComponent();
        DatabasePath.Text = Path.GetFullPath(Core.Catalog.DefaultDatabasePath());
        AgentBox.SelectedIndex = 0;
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape) Close();
        };
    }

    private void AgentChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Raised while the window is still being built, too.
        if (ConfigText is null) return;
        var claude = AgentBox.SelectedIndex == 0;
        ConfigFile.Text = claude ? "claude_desktop_config.json" : "~/.codex/config.toml";
        ConfigText.Text = claude ? AgentConfig.Claude() : AgentConfig.Codex();
    }

    private async void CopyConfig(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(ConfigText.Text ?? "");
    }

    private void RevealDatabase(object? sender, RoutedEventArgs e)
    {
        var path = DatabasePath.Text!;
        var start = OperatingSystem.IsMacOS() ? new ProcessStartInfo("open", ["-R", path])
            : OperatingSystem.IsWindows() ? new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            : new ProcessStartInfo("xdg-open", [Path.GetDirectoryName(path)!]);
        try
        {
            Process.Start(start);
        }
        catch (Win32Exception error)
        {
            _model.Message = error.Message;
        }
    }

    private async void AddFolder(object? sender, RoutedEventArgs e) => await _owner.PickFolder(this);

    private async void RemoveFolder(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path } && await Confirm(path)) _owner.RemoveFolder(path);
    }

    /// <summary>Removing drops status history, so it is asked for first.</summary>
    private Task<bool> Confirm(string path)
    {
        var cancel = new Button { Content = Strings.Cancel, IsCancel = true };
        var remove = new Button { Content = Strings.Remove };
        var dialog = new Window
        {
            Title = Strings.RemoveTitle,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new(20),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = Strings.RemoveTitle, FontSize = 15, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap, Classes = { "mono" } },
                    new TextBlock { Text = Strings.RemoveBody, TextWrapping = TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancel, remove },
                    },
                },
            },
        };
        cancel.Click += (_, _) => dialog.Close(false);
        remove.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(this);
    }
}
