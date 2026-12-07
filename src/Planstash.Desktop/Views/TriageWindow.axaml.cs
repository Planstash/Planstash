using Avalonia.Controls;
using Avalonia.Input;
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
        };
    }
}
