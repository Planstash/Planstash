using System.Text.Json;
using Planstash.Core.Abstractions;
using Planstash.Core.Services;

namespace Planstash.Cli.Commands;

internal sealed class StandupCommand(IStandupService standup, IRepositoryService repositories) : ICliCommand
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public Task<int> RunAsync(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json") continue;
            if (args[i] is "--since" or "--repo" && i + 1 < args.Length)
            {
                i++;
                continue;
            }
            return Task.FromResult(2);
        }
        var repo = CommandOptions.Value(args, "--repo");
        long? repoId = repo is null ? null : repositories.FindRepository(Path.GetFullPath(repo)).Id;
        var since = StandupWindow.Parse(CommandOptions.Value(args, "--since") ?? "24h", DateTimeOffset.Now);
        var report = standup.Report(since, repoId);
        Console.Write(args.Contains("--json") ? JsonSerializer.Serialize(report, Json) + Environment.NewLine
            : StandupFormatter.Markdown(report));
        return Task.FromResult(0);
    }
}
