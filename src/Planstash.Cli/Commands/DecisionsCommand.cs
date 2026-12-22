using System.Globalization;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

/// <summary>Lists the decisions recorded on plans, newest first. <c>--repo</c> takes a repository id or a folder.</summary>
internal sealed class DecisionsCommand(IDecisionService decisions, IRepositoryService repositories) : ICliCommand
{
    public Task<int> RunAsync(string[] args)
    {
        if (!CommandOptions.Only(args, ["--state", "--repo", "--query"], [])) return Task.FromResult(2);
        var filter = CommandOptions.Value(args, "--state") switch
        {
            null or "active" => DecisionFilter.Active,
            "superseded" => DecisionFilter.Superseded,
            "all" => DecisionFilter.All,
            _ => (DecisionFilter?)null,
        };
        if (filter is null)
        {
            Console.Error.WriteLine("--state must be active, superseded or all.");
            return Task.FromResult(2);
        }

        var repo = CommandOptions.Value(args, "--repo");
        long? repoId = null;
        if (repo is not null)
            repoId = long.TryParse(repo, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                ? id
                : repositories.FindRepository(Path.GetFullPath(repo)).Id;
        var query = CommandOptions.Value(args, "--query");
        string? cursor = null;
        do
        {
            var page = decisions.ListDecisions(repoId, query, filter.Value, limit: 100, cursor: cursor);
            foreach (var d in page.Decisions)
            {
                var at = DateTimeOffset.Parse(d.At, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                    .ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                Console.WriteLine($"{d.PlanId,-7} {at}  {d.Repo ?? "-",-24} {d.Actor}  {d.PlanTitle}{(d.SupersededAt is null ? "" : "  [superseded]")}");
                Console.WriteLine($"        {d.Body.ReplaceLineEndings("\n        ")}");
            }
            cursor = page.NextCursor;
        } while (cursor is not null);
        return Task.FromResult(0);
    }
}
