using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class TagCommand(IRelationService relations) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args is not [var id, _, ..] || args[1..].Any(a => a is not ['+' or '-', _, ..])) return Task.FromResult(2);
        var changed = relations.ChangeTags(id,
            args[1..].Where(a => a[0] == '+').Select(a => a[1..]).ToList(),
            args[1..].Where(a => a[0] == '-').Select(a => a[1..]).ToList());
        Console.WriteLine($"{changed.Id}{string.Concat(changed.Tags.Select(t => $" #{t}"))}");
        return Task.FromResult(0);
    }
}
