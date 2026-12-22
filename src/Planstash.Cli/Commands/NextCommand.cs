using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

internal sealed class NextCommand(IPlanService plans, IRepositoryService repositories) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (!CommandOptions.Only(args, ["--limit", "--path"], [])) return Task.FromResult(2);
        var limit = 5;
        if (CommandOptions.Value(args, "--limit") is { } text && !int.TryParse(text, CultureInfo.InvariantCulture, out limit))
            return Task.FromResult(2);
        var path = CommandOptions.Value(args, "--path");
        var repository = path is null ? null : repositories.FindRepository(Path.GetFullPath(path));
        foreach (var (p, handedOver, unblocks) in plans.ReadyPlans(repository?.Id, limit))
        {
            var why = string.Join(", ", new[]
            {
                handedOver ? "handed over" : null,
                unblocks > 0 ? $"unblocks {unblocks}" : null,
            }.OfType<string>());
            Console.WriteLine($"{p.Id,-7} {(p.Priority == PlanPriority.High ? "high" : "-"),-6} {p.Repo ?? "-",-24} {p.Title}{(why.Length > 0 ? $"  ({why})" : "")}");
        }
        return Task.FromResult(0);
    }
}
