using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Planstash.Cli;
using Planstash.Core;

const string Usage = """
    planstash scan <folder>
    planstash list [--status <status>] [--query <text>]
    planstash set-status <PL-id> <status> [--note <text>]
    planstash mcp
    """;

try
{
    switch (args)
    {
        case ["mcp"]:
            var builder = Host.CreateApplicationBuilder();
            // stdout carries the protocol; diagnostics go to stderr.
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
            builder.Services.AddSingleton(new Catalog());
            builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<PlanTools>();
            await builder.Build().RunAsync();
            return 0;

        case ["scan", var folder]:
            var report = new Catalog().Scan(folder);
            Console.WriteLine($"{report.Repositories} repositories, {report.Files} plan files " +
                $"(+{report.Added} new, {report.Updated} updated, {report.Moved} moved, {report.Missing} missing)");
            foreach (var issue in report.Issues) Console.Error.WriteLine(issue);
            return report.Completed ? 0 : 1;

        case ["list", .. var options]:
            var status = Option(options, "--status");
            var catalog = new Catalog();
            string? cursor = null;
            do
            {
                var page = catalog.ListPlans(statuses: status is null ? null : [status], query: Option(options, "--query"),
                    limit: 100, cursor: cursor);
                foreach (var p in page.Plans)
                    Console.WriteLine($"{p.Id,-7} {p.Status,-11} {p.Repo ?? "-",-24} {p.Title}");
                cursor = page.NextCursor;
            } while (cursor is not null);
            return 0;

        case ["set-status", var id, var next, .. var options]:
            var store = new Catalog();
            var changed = store.SetStatus(id, next, store.GetPlan(id).Plan.Revision, Option(options, "--note"));
            Console.WriteLine($"{changed.Id} {changed.Status}");
            return 0;

        default:
            Console.Error.WriteLine(Usage);
            return 2;
    }
}
catch (PlanstashException e)
{
    Console.Error.WriteLine($"{e.Code}: {e.Message}");
    return 1;
}

static string? Option(string[] options, string name)
{
    var i = Array.IndexOf(options, name);
    return i >= 0 && i + 1 < options.Length ? options[i + 1] : null;
}
