using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class SetStatusCommand(IPlanService plans) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args is not [var id, var next, .. var options]) return Task.FromResult(2);
        if (!CommandOptions.Only(options, ["--note"], [])) return Task.FromResult(2);
        var changed = plans.SetStatus(id, next, plans.GetPlan(id).Plan.Revision, CommandOptions.Value(options, "--note"));
        Console.WriteLine($"{changed.Id} {changed.Status}");
        return Task.FromResult(0);
    }
}
