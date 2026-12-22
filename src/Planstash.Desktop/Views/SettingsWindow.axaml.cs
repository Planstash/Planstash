using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Planstash.Core.Agents;
using Planstash.Core.Configuration;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class SettingsWindow : Window
{
    private readonly MainWindow _owner;
    private readonly MainViewModel _model;
    private readonly IShellService _shell;
    private readonly IAgentConfigProvider _agentConfig;
    private readonly AgentsViewModel _agents;
    private readonly ProfilesViewModel _profiles;
    private readonly BackupsViewModel _backups;
    private readonly UpdatesViewModel _updates;
    private readonly HotkeyViewModel _hotkey;

    public SettingsWindow(
        MainWindow owner, MainViewModel model, IShellService shell, IAgentConfigProvider agentConfig, AgentsViewModel agents,
        BackupsViewModel backups, UpdatesViewModel updates, HotkeyViewModel hotkey,
        CommandLineViewModel commandLine, AutoStartViewModel autoStart, ProfilesViewModel profiles)
    {
        _owner = owner;
        _model = model;
        _shell = shell;
        _agentConfig = agentConfig;
        InitializeComponent();
        DatabasePath.Text = Path.GetFullPath(PlanstashPaths.DefaultDatabasePath());
        AgentBox.SelectedIndex = 0;
        ToolsText.Text = agentConfig.Tools();
        InstructionsText.Text = agentConfig.Instructions();
        _agents = agents;
        agents.Message = "";
        agents.Refresh();
        AgentPanel.DataContext = agents;
        _profiles = profiles;
        profiles.Message = "";
        profiles.Refresh();
        ProfilePanel.DataContext = profiles;
        _backups = backups;
        backups.Message = "";
        backups.Refresh();
        BackupPanel.DataContext = backups;
        _updates = updates;
        updates.Refresh();
        UpdatePanel.DataContext = updates;
        _hotkey = hotkey;
        hotkey.Refresh();
        HotkeyPanel.DataContext = hotkey;
        autoStart.Refresh();
        AutoStartPanel.DataContext = autoStart;
        commandLine.Refresh();
        CommandLinePanel.DataContext = commandLine;
        AddHandler(KeyDownEvent, CaptureHotkey, RoutingStrategies.Tunnel);
        Closed += (_, _) => hotkey.Cancel();
        DataContext = model;
        // Row texts are computed, so they are rebuilt when the language changes.
        Localizer.Instance.PropertyChanged += OnLanguageChanged;
        Closed += (_, _) => Localizer.Instance.PropertyChanged -= OnLanguageChanged;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private void AgentChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Raised while the window is still being built, too.
        if (ConfigText is null) return;
        var claude = AgentBox.SelectedIndex == 0;
        ConfigFile.Text = claude ? "claude_desktop_config.json" : "~/.codex/config.toml";
        ConfigText.Text = claude ? _agentConfig.Claude() : _agentConfig.Codex();
    }

    private async void CopyConfig(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(ConfigText.Text ?? "");
    }

    private async void CopyInstructions(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(InstructionsText.Text ?? "");
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Localizer.Culture)) return;
        _agents.Message = "";
        _agents.Refresh();
        _profiles.Refresh();
        _backups.Message = "";
        _backups.Refresh();
        _updates.Refresh();
        _hotkey.Refresh();
    }

    private void CaptureHotkey(object? sender, KeyEventArgs e)
    {
        if (!_hotkey.IsCapturing) return;
        e.Handled = true;
        _hotkey.Press(OperatingSystem.IsMacOS() ? e.PhysicalKey.ToQwertyKey() : e.Key, e.KeyModifiers);
    }

    private async void ConnectAgent(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AgentRow row } && await ConfirmAgent(row, Strings.AgentAddTitle,
                $"{row.ConfigPath}\n\n{row.Integration.Preview(_agents.Command, row.Selected.Value)}", row.ConnectLabel))
            _agents.Connect(row);
    }

    private async void ProfileChosen(object? sender, SelectionChangedEventArgs e)
    {
        // An entry that is not there yet takes the choice when it is added.
        if (sender is not ComboBox { DataContext: AgentRow row, SelectedItem: ProfileOption chosen }) return;
        row.Selected = chosen;
        if (!row.CanDisconnect || chosen.Value == row.Profile) return;
        if (await ConfirmAgent(row, Strings.AgentAddTitle,
                $"{row.ConfigPath}\n\n{row.Integration.Preview(_agents.Command, row.Selected.Value)}", Strings.AgentUpdate))
            _agents.Connect(row);
        else _agents.Refresh();
    }

    private void DefaultChosen(object? sender, SelectionChangedEventArgs e) => _agents?.Refresh();

    private void SaveProfile(object? sender, RoutedEventArgs e)
    {
        _profiles.Save();
        _agents.Refresh();
    }

    private void DeleteProfile(object? sender, RoutedEventArgs e)
    {
        _profiles.Delete();
        _agents.Refresh();
    }

    private async void DisconnectAgent(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AgentRow row }
            && await ConfirmAgent(row, Strings.AgentRemoveTitle, row.ConfigPath, Strings.Remove))
            _agents.Disconnect(row);
    }

    private Task<bool> ConfirmAgent(AgentRow row, string title, string detail, string action) => Confirm(
        Localizer.Format(title, row.Name), detail,
        row.Integration is ClaudeCodeIntegration ? Strings.AgentCommandBody : Strings.AgentChangeBody, action);

    private async void RestoreBackup(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: BackupRow row }
            || !await Confirm(Strings.RestoreTitle, $"{row.Date}\n{row.Detail}", Strings.RestoreBody, Strings.RestoreAction))
            return;
        _backups.Restore(row);
        _owner.AfterRestore();
    }

    private void RevealBackups(object? sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_backups.Folder);
            _shell.RevealFile(_backups.Folder);
        }
        catch (Exception error) when (error is Win32Exception or IOException or UnauthorizedAccessException)
        {
            _backups.Message = error.Message;
        }
    }

    private void RevealDatabase(object? sender, RoutedEventArgs e)
    {
        try
        {
            _shell.RevealFile(DatabasePath.Text!);
        }
        catch (Win32Exception error)
        {
            _model.Message = error.Message;
        }
    }

    private async void AddFolder(object? sender, RoutedEventArgs e) => await _owner.PickFolder(this);

    private async void EditRules(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path }) await _owner.ReviewFolder(this, path);
    }

    private async void RemoveFolder(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string path } && await Confirm(Strings.RemoveTitle, path, Strings.RemoveBody, Strings.Remove))
            _owner.RemoveFolder(path);
    }

    /// <summary>Asked before removing a folder (history is dropped) or changing another tool's settings.</summary>
    private Task<bool> Confirm(string title, string detail, string body, string action)
    {
        var cancel = new Button { Content = Strings.Cancel, IsCancel = true };
        var remove = new Button { Content = action };
        var dialog = new Window
        {
            Title = title,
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
                    new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, Classes = { "mono" } },
                    new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap },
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
