using Planstash.Cli.Tui;
using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class TuiCommand(IPlanService plans) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args.Length != 0) return Task.FromResult(2);
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            Console.Error.WriteLine("planstash tui needs a terminal.");
            return Task.FromResult(1);
        }
        TuiScreen.Run(new TuiModel(plans));
        return Task.FromResult(0);
    }
}
