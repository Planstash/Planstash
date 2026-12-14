using System.Globalization;
using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class ArchiveAfterCommand(IPlanService plans) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args.Length > 1) return Task.FromResult(2);
        if (args.Length == 1)
        {
            if (!int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return Task.FromResult(2);
            plans.SetArchiveAfterDays(value);
        }
        var days = plans.ArchiveAfterDays();
        Console.WriteLine(days == 0 ? "Finished plans are never archived." : $"Finished plans are archived after {days} days.");
        return Task.FromResult(0);
    }
}
