using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Formatting;

namespace Planstash.Desktop.Views;

public sealed partial class ErrorWindow : Window
{
    private readonly ErrorReport _report;
    private readonly IShellService _shell;

    public ErrorWindow(ErrorReport report, IShellService shell)
    {
        _report = report;
        _shell = shell;
        InitializeComponent();
        Details.Text = report.Text;
    }

    private void OpenIssue(object? sender, RoutedEventArgs e)
    {
        try
        {
            _shell.OpenUrl(_report.IssueUrl());
        }
        catch (Win32Exception)
        {
            // No browser could be started; the text can still be copied.
        }
    }

    private async void Copy(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } clipboard) await clipboard.SetTextAsync(_report.Text);
    }

    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
}
