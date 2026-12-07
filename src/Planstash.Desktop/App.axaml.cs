using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Planstash.Core;

namespace Planstash.Desktop;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var model = new MainViewModel(new Catalog(), Settings.Default());
            ApplyTheme(model.Theme);
            var window = new MainWindow(model);
            var tray = new Tray(window, () => desktop.Shutdown());
            tray.Translate();
            Localizer.Instance.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Localizer.Culture)) tray.Translate();
            };
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.Theme)) ApplyTheme(model.Theme);
            };
            desktop.Exit += (_, _) => tray.Dispose();
            // Clicking the Dock icon brings a hidden window back.
            if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
                activation.Activated += (_, e) =>
                {
                    if (e.Kind == ActivationKind.Reopen) tray.Restore();
                };
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void ApplyTheme(string? theme) => RequestedThemeVariant = theme switch
    {
        "light" => ThemeVariant.Light,
        "dark" => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };
}
