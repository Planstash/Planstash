using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

/// <summary>Runs a plan's definition-of-done command, or stores one on a plan saved in Planstash.</summary>
internal sealed class VerifyCommand(IVerifyService verify) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args is not [var id, .. var options]) return Task.FromResult(2);

        if (options is ["--clear"])
        {
            verify.SetCommand(id, null);
            Console.WriteLine($"{id} verify command cleared.");
            return Task.FromResult(0);
        }
        if (options is ["--set", var command])
        {
            verify.SetCommand(id, command);
            Console.WriteLine($"{id} verify: {command.Trim()}");
            return Task.FromResult(0);
        }
        if (options is not []) return Task.FromResult(2);

        var run = verify.Run(id);
        var seconds = run.DurationMs / 1000.0;
        var exit = run.ExitCode is { } code ? $"exit {code}" : "did not finish";
        Console.WriteLine($"{id} {(run.Passed ? "passed" : "failed")} in {seconds:0.0} s ({exit}): {run.Command}");
        if (run.OutputTail.Length > 0) Console.WriteLine(run.OutputTail);
        return Task.FromResult(run.Passed ? 0 : 1);
    }
}
