using Planstash.Core.Abstractions;

namespace Planstash.Cli.Commands;

internal sealed class ScanCommand(IScanService scans) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (args is not [var folder]) return Task.FromResult(2);
        var report = scans.Scan(folder);
        Console.WriteLine($"{report.Repositories} repositories, {report.Files} plan files " +
            $"(+{report.Added} new, {report.Updated} updated, {report.Moved} moved, {report.Missing} missing)");
        foreach (var issue in report.Issues) Console.Error.WriteLine(issue);
        return Task.FromResult(report.Completed ? 0 : 1);
    }
}
