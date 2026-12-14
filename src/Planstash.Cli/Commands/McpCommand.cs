using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Planstash.Cli.Mcp;
using Planstash.Core.Abstractions;
using Planstash.Core.DependencyInjection;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

/// <summary>Serves the MCP tools and prompts over stdio. Builds its own host so that stdout carries only the protocol.</summary>
internal sealed class McpCommand : ICliCommand
{
    public async Task<int> RunAsync(string[] args)
    {
        if (args is not ([] or ["--profile", _])) return 2;
        var builder = Host.CreateApplicationBuilder();
        // Diagnostics go to stderr.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddSingleton(new AgentSession(args is [_, var profile] ? profile : null));
        builder.Services.AddPlanstashCore();
        builder.Services.AddMcpServer(o => o.ServerInstructions = ServerInstructions.Text).WithStdioServerTransport()
            .WithTools<PlanTools>().WithTools<StandupTools>().WithPrompts<PlanPrompts>();

        var host = builder.Build();
        // Open the catalog now so that a problem with it is reported at startup, not on the first call.
        host.Services.GetRequiredService<IPlanService>();
        // A profile that does not exist stops the server instead of leaving it unrestricted.
        try
        {
            host.Services.GetRequiredService<IProfileService>().Current();
        }
        catch (PlanstashException e)
        {
            await Console.Error.WriteLineAsync($"{e.Code}: {e.Message}");
            return 1;
        }
        var daily = Task.Run(host.Services.GetRequiredService<IBackupService>().TryCreateDaily);
        await host.RunAsync();
        await daily;
        return 0;
    }
}
