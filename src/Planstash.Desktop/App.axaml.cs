using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.DependencyInjection;
using Planstash.Desktop.Formatting;
using Planstash.Desktop.Localization;
using Planstash.Desktop.Resources;
using Planstash.Desktop.Services;
using Planstash.Desktop.ViewModels;
using Planstash.Desktop.Views;

namespace Planstash.Desktop;

public sealed class App : Application
{
    private AboutWindow? _about;

    internal static SingleInstance? Instance { get; set; }
    internal static string? StartLink { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        SetApplicationMenu();
    }

    // Without a menu of its own, macOS shows Avalonia's "About Avalonia" in the application menu.
    private void SetApplicationMenu()
    {
        var about = new NativeMenuItem();
        about.Click += (_, _) =>
        {
            if (_about is null)
            {
                _about = new AboutWindow();
                _about.Closed += (_, _) => _about = null;
                _about.Show();
            }
            _about.Activate();
        };
        void Translate() => about.Header = Strings.AboutApp;
        Translate();
        Localizer.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Localizer.Culture)) Translate();
        };
        NativeMenu.SetMenu(this, [about]);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new ServiceCollection().AddPlanstashDesktop().BuildServiceProvider();
            services.GetRequiredService<IMcpBinaryInstaller>().RefreshIfInstalled();
            _ = Task.Run(services.GetRequiredService<IBackupService>().TryCreateDaily);
            var model = services.GetRequiredService<MainViewModel>();
            ApplyTheme(model.Theme);
            ErrorWindow? failure = null;
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                Console.Error.WriteLine(e.Exception);
                model.Message = e.Exception.Message;
                e.Handled = true;
                if (failure is not null) return;
                failure = new ErrorWindow(new ErrorReport(e.Exception), services.GetRequiredService<IShellService>());
                failure.Closed += (_, _) => failure = null;
                failure.Show();
            };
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
            model.Noticed += notice => tray.Notify(notice.Title, notice.Body);
            var hotkey = services.GetRequiredService<IGlobalHotkey>();
            var shortcut = services.GetRequiredService<HotkeyViewModel>();
            void RegisterShortcut()
            {
                hotkey.Attach(window);
                shortcut.Start(QuickNote);
            }
            // Opened can be raised again after hiding to the tray.
            window.Opened += (_, _) => RegisterShortcut();
            void Open(string? planId)
            {
                tray.Restore();
                if (planId is null) return;
                // An earlier link's "no such plan" must not stay over this one.
                model.Message = "";
                model.Reveal(planId);
            }
            Instance?.Listen(planId => Dispatcher.UIThread.Post(() => Open(planId)));
            services.GetRequiredService<AutoStartViewModel>().Repair();
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.Theme)) ApplyTheme(model.Theme);
            };
            desktop.Exit += (_, _) => services.Dispose();
            // Clicking the Dock icon brings a hidden window back. macOS also delivers links here, not as arguments.
            if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
                activation.Activated += (_, e) =>
                {
                    if (e.Kind == ActivationKind.Reopen) tray.Restore();
                    else if (e is ProtocolActivatedEventArgs { Uri: var uri } && PlanLink.TryParse(uri.OriginalString, out var planId))
                        Open(planId);
                };
            // The window is often hidden, so closing another one must not end the app.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (desktop.Args?.Contains(IAutoStart.HiddenArgument) == true)
            {
                RegisterShortcut();
                Dispatcher.UIThread.Post(async () => await window.StartHidden());
            }
            else
            {
                desktop.MainWindow = window;
                if (PlanLink.TryParse(StartLink, out var planId)) Dispatcher.UIThread.Post(() => model.Reveal(planId));
            }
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
