using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Planstash.Core.Configuration;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class SettingsWindow : Window
{
    private readonly MainWindow _owner;
    private readonly MainViewModel _model;
    private readonly IShellService _shell;
    private readonly IAgentConfigProvider _agentConfig;

    public SettingsWindow(MainWindow owner, MainViewModel model, IShellService shell, IAgentConfigProvider agentConfig)
    {
        _owner = owner;
        _model = model;
        _shell = shell;
        _agentConfig = agentConfig;
        DataContext = model;
        InitializeComponent();
        DatabasePath.Text = Path.GetFullPath(PlanstashPaths.DefaultDatabasePath());
        AgentBox.SelectedIndex = 0;
        InstructionsText.Text = agentConfig.Instructions();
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
