using Microsoft.Extensions.DependencyInjection;
using Planstash.Core.Abstractions;
using Planstash.Core.Agents;
using Planstash.Core.Configuration;
using Planstash.Core.DependencyInjection;
using Planstash.Core.Models;
using Planstash.Core.Updates;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Services;
using Planstash.Desktop.Services.AutoStart;
using Planstash.Desktop.Services.Hotkeys;
using Planstash.Desktop.ViewModels;
using Planstash.Desktop.Views;

namespace Planstash.Desktop.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers everything the desktop app is built from.</summary>
    public static IServiceCollection AddPlanstashDesktop(
        this IServiceCollection services, string? databasePath = null, AgentLocations? agentLocations = null,
        IMcpBinaryInstaller? installer = null) =>
        services
            .AddSingleton(agentLocations ?? AgentLocations.Current())
            .AddSingleton(installer ?? DefaultInstaller())
            .AddSingleton<IProcessRunner>(_ => new ProcessRunner())
            .AddSingleton(provider => AgentCatalog.Create(
                provider.GetRequiredService<AgentLocations>(), provider.GetRequiredService<IProcessRunner>()))
            .AddSingleton<AgentsViewModel>()
            .AddSingleton<ProfilesViewModel>()
            .AddPlanstashCore(databasePath)
            .AddSingleton<ISettingsStore>(_ => JsonSettingsStore.Default())
            .AddSingleton<IAgentConfigProvider, AgentConfigProvider>()
            .AddSingleton<IShellService, ShellService>()
            .AddSingleton<ITrayService, TrayService>()
            .AddSingleton<IGlobalHotkey>(_ => OperatingSystem.IsMacOS() ? new MacHotkey()
                : OperatingSystem.IsWindows() ? new WindowsHotkey()
                : new NoHotkey())
            .AddSingleton<Func<TriageWindow>>(provider => () =>
                new TriageWindow(new TriageViewModel(provider.GetRequiredService<IPlanService>())))
            .AddSingleton<Func<IRootWatcher>>(provider => provider.GetRequiredService<IRootWatcher>)
            .AddSingleton<MainViewModel>()
            .AddSingleton<BackupsViewModel>()
            .AddSingleton<HotkeyViewModel>()
            .AddSingleton(_ => CreateAutoStart())
            .AddSingleton<AutoStartViewModel>()
            .AddSingleton<ICommandLineLink>(provider => new CommandLineLink(provider.GetRequiredService<IMcpBinaryInstaller>(),
                new ProcessRunner(TimeSpan.FromMinutes(5)), "/usr/local/bin/planstash"))
            .AddSingleton(provider => new CommandLineViewModel(provider.GetRequiredService<ICommandLineLink>(),
                provider.GetRequiredService<IMcpBinaryInstaller>(), OperatingSystem.IsMacOS()))
            .AddSingleton<IUpdateChecker>(_ => GitHubUpdateChecker.Create())
            .AddSingleton<UpdatesViewModel>()
            .AddSingleton<Func<string, PreviewWindow>>(provider => root => new PreviewWindow(new PreviewViewModel(
                provider.GetRequiredService<IScanService>(), provider.GetRequiredService<IScanRuleService>(), root)))
            .AddSingleton<Func<Action<string>, Action<long?>, ActivityWindow>>(provider => (openPlan, openRepository) =>
                new ActivityWindow(new ActivityViewModel(provider.GetRequiredService<IActivityService>(), provider.GetRequiredService<IAgentScorecard>(), provider.GetRequiredService<IConflictService>(),
                    new DecisionsViewModel(provider.GetRequiredService<IDecisionService>(), provider.GetRequiredService<IRepositoryService>()),
                    provider.GetRequiredService<IStandupService>()),
                    provider.GetRequiredService<IRepositoryService>(), openPlan, openRepository))
            .AddSingleton<Func<Action<string>, GraphWindow>>(provider => openPlan =>
                new GraphWindow(new GraphViewModel(provider.GetRequiredService<IRelationService>(),
                    provider.GetRequiredService<IRepositoryService>()), provider.GetRequiredService<IRepositoryService>(), openPlan))
            .AddSingleton<Func<string, SplitWindow>>(provider => plan =>
                new SplitWindow(new SplitViewModel(provider.GetRequiredService<ISplitService>(), plan)))
            .AddSingleton<MainWindow>();

    private static IAutoStart CreateAutoStart()
    {
        var executable = Environment.ProcessPath ?? "";
        if (OperatingSystem.IsWindows()) return new WindowsAutoStart(executable);
        if (!OperatingSystem.IsMacOS()) return new NoAutoStart();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new MacAutoStart(Path.Combine(home, "Library", "LaunchAgents", "app.planstash.desktop.plist"), executable);
    }

    /// <summary>From the binary shipped next to the app to a fixed place in the user's application data.</summary>
    private static McpBinaryInstaller DefaultInstaller()
    {
        var installed = PlanstashPaths.InstalledBinary();
        return new(Path.Combine(AppContext.BaseDirectory, Path.GetFileName(installed)), installed);
    }
}
