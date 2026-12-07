using Microsoft.Extensions.DependencyInjection;
using Planstash.Core.Abstractions;
using Planstash.Core.DependencyInjection;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Services;
using Planstash.Desktop.ViewModels;
using Planstash.Desktop.Views;

namespace Planstash.Desktop.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers everything the desktop app is built from.</summary>
    public static IServiceCollection AddPlanstashDesktop(this IServiceCollection services, string? databasePath = null) =>
        services
            .AddPlanstashCore(databasePath)
            .AddSingleton<ISettingsStore>(_ => JsonSettingsStore.Default())
            .AddSingleton<IAgentConfigProvider, AgentConfigProvider>()
            .AddSingleton<IShellService, ShellService>()
            .AddSingleton<ITrayService, TrayService>()
            .AddSingleton<Func<IRootWatcher>>(provider => provider.GetRequiredService<IRootWatcher>)
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>();
}
