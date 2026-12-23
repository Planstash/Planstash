using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Desktop.Views;

public sealed partial class EditPlanWindow : Window
{
    private readonly PlanEditViewModel _model;
    private bool _asking;
    private bool _done;

    public EditPlanWindow(PlanEditViewModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
        Title = $"{Strings.EditPlan} · {model.Id}";
        Opened += (_, _) => BodyBox.Focus();
        Closing += AskBeforeDiscarding;
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!e.KeyModifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control)
                || e.Key is not (Key.S or Key.Enter)) return;
            e.Handled = true;
            Save(this, new RoutedEventArgs());
        }, RoutingStrategies.Tunnel);
    }

    private void Cancel(object? sender, RoutedEventArgs e) => Close();

    private void Save(object? sender, RoutedEventArgs e)
    {
        if (!_model.Save()) return;
        _done = true;
        Close();
    }

    private async void AskBeforeDiscarding(object? sender, WindowClosingEventArgs e)
    {
        if (_done || !_model.IsChanged) return;
        e.Cancel = true;
        if (_asking) return;
        _asking = true;
        _done = await ConfirmDialog.Show(this, Strings.DiscardTitle, null, Strings.DiscardBody, Strings.Discard);
        _asking = false;
        if (_done) Close();
    }
}
