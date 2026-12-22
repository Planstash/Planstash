using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

/// <summary>Open and in-progress plans whose referenced files say the code has moved past them.</summary>
internal sealed class StaleCommand(IPlanService plans, IStalenessService staleness) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args.Length != 0) return Task.FromResult(2);
        var outdated = new List<PlanSummary>();
        string? cursor = null;
        do
        {
            var page = plans.ListPlans(statuses: [PlanStatus.Open, PlanStatus.InProgress], limit: 100, cursor: cursor, stale: true);
            outdated.AddRange(page.Plans);
            cursor = page.NextCursor;
        } while (cursor is not null);

        var judged = staleness.ForPlans(outdated);
        foreach (var p in outdated)
        {
            if (!judged.TryGetValue(p.Id, out var s)) continue;
            Console.WriteLine($"{p.Id,-7} {p.Status,-11} {p.Repo ?? "-",-24} {p.Title}");
            Console.WriteLine($"        {s.Missing} of {s.Referenced} referenced paths missing, {s.Changed} changed since the plan was last edited");
            if (s.MissingPaths.Count > 0) Console.WriteLine($"        missing: {string.Join(", ", s.MissingPaths)}");
            if (s.ChangedPaths.Count > 0) Console.WriteLine($"        changed: {string.Join(", ", s.ChangedPaths)}");
        }
        return Task.FromResult(0);
    }
}
