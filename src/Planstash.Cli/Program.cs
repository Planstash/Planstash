using Microsoft.Extensions.DependencyInjection;
using Planstash.Cli.Commands;
using Planstash.Core.Abstractions;
using Planstash.Core.Configuration;
using Planstash.Core.DependencyInjection;
using Planstash.Core.Exceptions;

if (args is ["--version"])
{
    Console.WriteLine(PlanstashVersion.Line);
    return 0;
}
// The doctor must work when the catalog does not open, so it does not go through the services below.
if (args is ["doctor", .. var doctorArgs]) return DoctorCommand.Run(doctorArgs);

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
        "decisions" => ActivatorUtilities.CreateInstance<DecisionsCommand>(services),
        "set-status" => ActivatorUtilities.CreateInstance<SetStatusCommand>(services),
        "answer" => ActivatorUtilities.CreateInstance<AnswerCommand>(services),
        "verify" => ActivatorUtilities.CreateInstance<VerifyCommand>(services),
        "next" => ActivatorUtilities.CreateInstance<NextCommand>(services),
        "agents" => ActivatorUtilities.CreateInstance<AgentsCommand>(services),
        "conflicts" => ActivatorUtilities.CreateInstance<ConflictsCommand>(services),
        "standup" => ActivatorUtilities.CreateInstance<StandupCommand>(services),
        "priority" => ActivatorUtilities.CreateInstance<PriorityCommand>(services),
        "stale" => ActivatorUtilities.CreateInstance<StaleCommand>(services),
        "split" => ActivatorUtilities.CreateInstance<SplitCommand>(services),
        "archive-after" => ActivatorUtilities.CreateInstance<ArchiveAfterCommand>(services),
        "tag" => ActivatorUtilities.CreateInstance<TagCommand>(services),
        "profile" => ActivatorUtilities.CreateInstance<ProfileCommand>(services),
        "backup" => ActivatorUtilities.CreateInstance<BackupCommand>(services),
        "tui" => ActivatorUtilities.CreateInstance<TuiCommand>(services),
        "mcp" => new McpCommand(),
        _ => null,
    };

    // MCP makes its daily copy in the background, so that the server starts at once.
    if (command is not (null or McpCommand)) services.GetRequiredService<IBackupService>().TryCreateDaily();

    var code = command is null ? 2 : await command.RunAsync(args[1..]);
    if (code == 2)
        Console.Error.WriteLine("""
            planstash scan <folder>
            planstash list [--status <status>] [--query <text>] [--priority <priority>] [--group <name>] [--tag <tag>]... [--archived] [--waiting]
            planstash decisions [--repo <id or folder>] [--query <text>] [--state active|superseded|all]
            planstash next [--path <folder>] [--limit <n>]
            planstash agents --stats [--days <n>] [--json]
            planstash stale
            planstash conflicts
            planstash standup [--since 24h|7d|<date>] [--repo <folder>] [--json]
            planstash priority <PL-id> normal|high
            planstash split <PL-id> --by-heading 1-6 [--group <name>] [--chain]
            planstash archive-after [<days>]
            planstash tag <PL-id> +<tag>|-<tag>...
            planstash set-status <PL-id> <status> [--note <text>]
            planstash answer <PL-id> <text> [--question <number>]
            planstash verify <PL-id> [--set <command> | --clear]
            planstash backup create [--to <file>] | list | restore <file or name> [--yes]
            planstash tui
            planstash profile list | delete <name> | default <name>|none
            planstash profile set <name> --access read|work|manage [--repo <folder>]... [--unassigned] [--all-repos]
            planstash mcp [--profile <name>]
            planstash doctor [--fix] [--online] [--json]
            planstash --version
            """);
    return code;
}
catch (PlanstashException e)
{
    Console.Error.WriteLine($"{e.Code}: {e.Message}");
    return 1;
}
