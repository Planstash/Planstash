using Avalonia.Controls;
using Avalonia.Interactivity;
using Planstash.Core.Exceptions;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class SplitWindow : Window
{
    private readonly SplitViewModel _model;

    public SplitWindow(SplitViewModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();

    private void Split(object? sender, RoutedEventArgs e)
    {
        try
        {
            _model.Split();
            Close();
        }
        catch (PlanstashException error)
        {
            Hint.Text = error.Message;
        }
    }
}
