using Avalonia.Controls;
using Avalonia.Interactivity;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

/// <summary>Closes with true when the user chose to track what is ticked.</summary>
public sealed partial class PreviewWindow : Window
{
    private readonly PreviewViewModel _model;

    public PreviewWindow(PreviewViewModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
        Opened += async (_, _) => await model.LoadAsync();
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm(object? sender, RoutedEventArgs e)
    {
        _model.Save();
        Close(true);
    }
}
