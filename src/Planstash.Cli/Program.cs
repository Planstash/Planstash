using Microsoft.Extensions.DependencyInjection;
using Planstash.Cli.Commands;
using Planstash.Core.DependencyInjection;
using Planstash.Core.Exceptions;

try
{
    // Commands are created on demand, so the catalog opens only when one needs it. MCP builds its own host.
    await using var services = new ServiceCollection()
        .AddPlanstashCore()
        .BuildServiceProvider();

    ICliCommand? command = args.FirstOrDefault() switch
    {
        "scan" => ActivatorUtilities.CreateInstance<ScanCommand>(services),
        "list" => ActivatorUtilities.CreateInstance<ListCommand>(services),
        "set-status" => ActivatorUtilities.CreateInstance<SetStatusCommand>(services),
        "mcp" => new McpCommand(),
        _ => null,
    };

    var code = command is null ? 2 : await command.RunAsync(args[1..]);
    if (code == 2)
        Console.Error.WriteLine("""
            planstash scan <folder>
            planstash list [--status <status>] [--query <text>]
            planstash set-status <PL-id> <status> [--note <text>]
            planstash mcp
            """);
    return code;
}
catch (PlanstashException e)
{
    Console.Error.WriteLine($"{e.Code}: {e.Message}");
    return 1;
}
