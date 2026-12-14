using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class PriorityCommand(IRelationService relations) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args is not [var id, var priority]) return Task.FromResult(2);
        var changed = relations.SetPriority(id, priority);
        Console.WriteLine($"{changed.Id} {changed.Priority}");
        return Task.FromResult(0);
    }
}
