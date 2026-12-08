using Avalonia;
using Planstash.Core.Configuration;
using Planstash.Desktop;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Services;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var instance = SingleInstance.Acquire(PlanstashPaths.DefaultDatabasePath());
        if (instance is null) return;
        App.Instance = instance;
        var builder = BuildAvaloniaApp();
        if (args.Contains(IAutoStart.HiddenArgument)) builder = builder.With(new MacOSPlatformOptions { ShowInDock = false });
        builder.StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
}
