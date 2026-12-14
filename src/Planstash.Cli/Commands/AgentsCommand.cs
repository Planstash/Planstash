using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Cli.Commands;

internal sealed class AgentsCommand(IAgentScorecard scorecard) : ICliCommand
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public Task<int> RunAsync(string[] args)
    {
        // Every argument is a flag, or the number after --days.
        var stray = args.Where((arg, i) => arg is not ("--stats" or "--json" or "--days") && !(i > 0 && args[i - 1] == "--days"));
        if (!args.Contains("--stats") || stray.Any()) return Task.FromResult(2);
        var days = 7;
        if (CommandOptions.Value(args, "--days") is { } text && !int.TryParse(text, CultureInfo.InvariantCulture, out days))
            return Task.FromResult(2);
        if (days is < 1 or > 366) return Task.FromResult(2);

        var rows = scorecard.Scorecard(days).Select(ToRow).ToList();
        if (args.Contains("--json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(new Report(days, true, rows), Json));
            return Task.FromResult(0);
        }

        Console.WriteLine($"Agents, last {days} day(s). Names are self-reported by each client.");
        if (rows.Count == 0)
        {
            Console.WriteLine("No agent closed, claimed or handed off a plan in this period.");
            return Task.FromResult(0);
        }
        Console.WriteLine($"{"AGENT",-28} {"CLOSED",6} {"REOPENED",8} {"REOPEN %",8} {"HANDOFFS",8} {"SHORT",5} {"STALE",5} {"MEDIAN",12}");
        foreach (var r in rows)
        {
            Console.WriteLine($"{r.Agent,-28} {r.PlansClosed,6} {r.ClosuresReopened,8} {Percent(r.ReopenRate),8} {r.HandoffsReleased,8} {r.ShortHandoffs,5} {r.StaleClaims,5} {Minutes(r.MedianClaimToCloseMinutes),12}");
        }
        return Task.FromResult(0);
    }

    private static Row ToRow(AgentScore s) => new(s.Agent, s.PlansClosed, s.ClosuresReopened,
        s.ReopenRate is { } rate ? Math.Round(rate, 3) : null,
        s.HandoffsReleased, s.ShortHandoffs, s.StaleClaims,
        s.MedianClaimToClose is { } median ? Math.Round(median.TotalMinutes, 1) : null);

    private static string Percent(double? rate) => rate is { } value ? $"{Math.Round(value * 100):0}%" : "-";

    private static string Minutes(double? minutes) => minutes is { } value ? $"{Math.Round(value):0} min" : "-";

    private sealed record Report(int Days, bool SelfReportedNames, IReadOnlyList<Row> Agents);

    private sealed record Row(
        string Agent,
        int PlansClosed,
        int ClosuresReopened,
        double? ReopenRate,
        int HandoffsReleased,
        int ShortHandoffs,
        int StaleClaims,
        double? MedianClaimToCloseMinutes);
}
