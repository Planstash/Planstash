using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Planstash.Core.Abstractions;
using Planstash.Core.Exceptions;
using Planstash.Core.Services;

namespace Planstash.Cli.Mcp;

[McpServerToolType]
public sealed class StandupTools(IStandupService standup, IRepositoryService repositories, IScanService scans)
{
    [McpServerTool(Name = "standup_summary", ReadOnly = true)]
    [Description("The standup since a time: plans closed, opened, in progress, stuck (claim expired or no activity for a week) and blocked, grouped by repository. The same as Markdown in markdown. Read only.")]
    public CallToolResult StandupSummary(
        [Description("A span such as 24h or 7d, or a local date such as 2026-12-14. Default 24h.")] string since = "24h",
        [Description("Only this repository's id.")] long? repo_id = null,
        [Description("Your working folder (absolute). Only its repository; do not combine with repo_id.")] string? path = null) =>
        ToolResults.Run(() =>
        {
            var stale = scans.Refresh(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(3));
            var repository = path is null ? null : repositories.FindRepository(path);
            if (repository is not null && repo_id is not null && repo_id != repository.Id)
                throw new PlanstashException("invalid_input", "Pass either path or repo_id, not both.");
            var report = standup.Report(StandupWindow.Parse(since, DateTimeOffset.Now), repository?.Id ?? repo_id);
            return new
            {
                report.Since,
                report.GeneratedAt,
                report.Repositories,
                markdown = StandupFormatter.Markdown(report),
                repository,
                stale,
                last_scan_at = repositories.LastScanAt(),
            };
        });
}
