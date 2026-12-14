using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Planstash.Cli.Mcp;
using Planstash.Core.Abstractions;
using Planstash.Core.DependencyInjection;

namespace Planstash.Cli.Commands;

/// <summary>Serves the MCP tools and prompts over stdio. Builds its own host so that stdout carries only the protocol.</summary>
internal sealed class McpCommand : ICliCommand
{
    public async Task<int> RunAsync(string[] args)
    {
        if (args.Length != 0) return 2;
        var builder = Host.CreateApplicationBuilder();
        // Diagnostics go to stderr.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddPlanstashCore();
        builder.Services.AddMcpServer(o => o.ServerInstructions = ServerInstructions.Text).WithStdioServerTransport()
            .WithTools<PlanTools>().WithPrompts<PlanPrompts>();

        var host = builder.Build();
        // Open the catalog now so that a problem with it is reported at startup, not on the first call.
        host.Services.GetRequiredService<IPlanService>();
        var daily = Task.Run(host.Services.GetRequiredService<IBackupService>().TryCreateDaily);
        await host.RunAsync();
        await daily;
        return 0;
    }
}
