using System.Globalization;
using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class BackupCommand(IBackupService backups) : ICliCommand
{
    public Task<int> RunAsync(string[] args) => Task.FromResult(args switch
    {
        ["create"] => Create(null),
        ["create", "--to", var target] => Create(target),
        ["list"] => List(),
        ["restore", var source] => Restore(source, confirmed: false),
        ["restore", var source, "--yes"] => Restore(source, confirmed: true),
        _ => 2,
    });

    private int Create(string? target)
    {
        Console.WriteLine(backups.Create(target).Path);
        return 0;
    }

    private int List()
    {
        foreach (var b in backups.List())
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{b.Name}  {b.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}  {b.Reason,-11}  {b.Size / 1024} KiB"));
        return 0;
    }

    private int Restore(string source, bool confirmed)
    {
        if (!confirmed)
        {
            if (Console.IsInputRedirected)
            {
                Console.Error.WriteLine("Add --yes to restore without a prompt.");
                return 1;
            }
            Console.Write($"Replace the catalog with {source}? The current content is backed up first. Type yes: ");
            if (Console.ReadLine()?.Trim() != "yes") return 1;
        }
        backups.Restore(source);
        Console.WriteLine("Restored.");
        return 0;
    }
}
