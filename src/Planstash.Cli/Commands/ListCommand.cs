using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

internal sealed class ListCommand(IPlanService plans) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (!CommandOptions.Only(args, ["--status", "--query", "--priority", "--group", "--tag"], ["--archived", "--waiting"])) return Task.FromResult(2);
        var status = CommandOptions.Value(args, "--status");
        string? cursor = null;
        do
        {
            var page = plans.ListPlans(statuses: status is null ? null : [status], query: CommandOptions.Value(args, "--query"),
                limit: 100, cursor: cursor, group: CommandOptions.Value(args, "--group"),
                priority: CommandOptions.Value(args, "--priority"), tags: CommandOptions.Values(args, "--tag"),
                archived: args.Contains("--archived"), waiting: args.Contains("--waiting"));
            foreach (var p in page.Plans)
                Console.WriteLine($"{p.Id,-7} {p.Status,-11} {(p.Priority == PlanPriority.High ? "high" : "-"),-6} {p.Repo ?? "-",-24} {p.Title}{string.Concat(p.Tags.Select(t => $" #{t}"))}{(p.Waiting ? " (waiting for you)" : "")}");
            cursor = page.NextCursor;
        } while (cursor is not null);
        return Task.FromResult(0);
    }
}
