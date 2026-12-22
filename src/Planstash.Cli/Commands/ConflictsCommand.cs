using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class ConflictsCommand(IConflictService conflicts) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args.Length != 0) return Task.FromResult(2);
        var overlaps = conflicts.Overlaps();
        if (overlaps.Count == 0) Console.WriteLine("No claimed plans change the same files.");
        foreach (var overlap in overlaps)
        {
            Console.WriteLine($"{overlap.FirstId} ({overlap.FirstOwner}) and {overlap.SecondId} ({overlap.SecondOwner}) "
                + $"in {overlap.Repo}: {overlap.SharedCount} shared file{(overlap.SharedCount == 1 ? "" : "s")}");
            foreach (var file in overlap.SharedFiles) Console.WriteLine($"  {file}");
            if (overlap.SharedCount > overlap.SharedFiles.Count) Console.WriteLine($"  and {overlap.SharedCount - overlap.SharedFiles.Count} more");
        }
        return Task.FromResult(0);
    }
}
