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
        // Windows passes a link as the argument. Whoever wrote the link gets no say in the other arguments.
        var fromLink = args.Any(a => a.StartsWith(PlanLink.Scheme + ":", StringComparison.OrdinalIgnoreCase));
        var link = fromLink && args.Length == 1 ? args[0] : null;
        using var instance = SingleInstance.Acquire(PlanstashPaths.DefaultDatabasePath(), link);
        if (instance is null) return;
        App.Instance = instance;
        App.StartLink = link;
        var builder = BuildAvaloniaApp();
        if (fromLink) args = [];
        if (args.Contains(IAutoStart.HiddenArgument)) builder = builder.With(new MacOSPlatformOptions { ShowInDock = false });
        builder.StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
}
