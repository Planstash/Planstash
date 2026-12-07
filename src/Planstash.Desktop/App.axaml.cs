using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.DependencyInjection;
using Planstash.Desktop.ViewModels;
using Planstash.Desktop.Views;

namespace Planstash.Desktop;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new ServiceCollection().AddPlanstashDesktop().BuildServiceProvider();
            services.GetRequiredService<IMcpBinaryInstaller>().RefreshIfInstalled();
            _ = Task.Run(services.GetRequiredService<IBackupService>().TryCreateDaily);
            var model = services.GetRequiredService<MainViewModel>();
            ApplyTheme(model.Theme);
            var window = services.GetRequiredService<MainWindow>();
            var tray = services.GetRequiredService<ITrayService>();
            QuickNoteWindow? note = null;
            void QuickNote()
            {
                if (note is null)
                {
                    note = new QuickNoteWindow(services.GetRequiredService<IPlanService>());
                    note.Closed += (_, _) => note = null;
                    note.Show();
                }
                note.Activate();
            }
            tray.Attach(window, () => desktop.Shutdown(), QuickNote);
            var hotkey = services.GetRequiredService<IGlobalHotkey>();
            window.Opened += (_, _) =>
            {
                // Opened can be raised again after hiding to the tray.
                hotkey.Dispose();
                if (!hotkey.Register(window, QuickNote))
                    Console.Error.WriteLine("The quick note shortcut could not be registered.");
            };
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.Theme)) ApplyTheme(model.Theme);
            };
            desktop.Exit += (_, _) => services.Dispose();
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
