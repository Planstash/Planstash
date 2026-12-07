using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class TriageWindow : Window
{
    public TriageWindow(TriageViewModel model)
    {
        DataContext = model;
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            if (e.KeyModifiers != KeyModifiers.None) return;
            if (e.Key == Key.O) model.MarkCommand.Execute(PlanStatus.Open);
            else if (e.Key == Key.C) model.MarkCommand.Execute(PlanStatus.Closed);
            else if (e.Key == Key.X) model.MarkCommand.Execute(PlanStatus.Cancelled);
            else if (e.Key == Key.L) model.LaterCommand.Execute(null);
        };
    }

    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
}
