using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Core.Services;

namespace Planstash.Tests;

public sealed class StandupTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-standup-").FullName;
    private readonly string _notes;
    private readonly FixedClock _clock = new(DateTimeOffset.UtcNow);
    private readonly TestCatalog _catalog;

    public StandupTests()
    {
        _notes = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(_notes);
        File.WriteAllText(Path.Combine(_notes, "PLAN.md"), "# Docs");
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"), _clock);
        _catalog.Scans.Scan(_notes);
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private long NotesId => _catalog.Repositories.ListRepositories().Single(r => r.Name == "notes").Id;

    private StandupReport Report(TimeSpan window, long? repoId = null) =>
        _catalog.Standup.Report(_clock.GetUtcNow() - window, repoId);

    private static StandupRepository Group(StandupReport report, string? repo) =>
        report.Repositories.Single(r => r.Repo == repo);

    [Fact]
    public void ClosedAndOpenedWorkIsGroupedByRepository()
    {
        var loose = _catalog.Plans.SavePlan("Loose idea", "# Loose");
        var docs = _catalog.Plans.SavePlan("Write docs", "x", NotesId, actor: "mcp:codex");
        _catalog.Plans.SetStatus(docs.Id, "closed", docs.Revision, actor: "mcp:claude");

        var report = Report(TimeSpan.FromHours(24));

        Assert.Equal(new string?[] { "notes", null }, report.Repositories.Select(r => r.Repo));
        var notes = Group(report, "notes");
        var closed = Assert.Single(notes.Closed);
        Assert.Equal((docs.Id, "mcp:claude"), (closed.Id, closed.Owner));
        Assert.Equal(docs.Id, Assert.Single(notes.Opened).Id);
        var outside = Group(report, null);
        Assert.Equal(loose.Id, Assert.Single(outside.Opened).Id);
        Assert.Empty(outside.Closed);
    }

    [Fact]
    public void HistoryBeforeTheWindowIsLeftOut()
    {
        var old = _catalog.Plans.SavePlan("Old", "x");
        _catalog.Plans.SetStatus(old.Id, "closed", old.Revision);
        _catalog.AgeHistory(3);
        var fresh = _catalog.Plans.SavePlan("New", "x");

        var report = Report(TimeSpan.FromHours(24));

        var only = Assert.Single(Assert.Single(report.Repositories).Opened);
        Assert.Equal(fresh.Id, only.Id);
        Assert.Empty(Assert.Single(report.Repositories).Closed);
    }

    [Fact]
    public void InProgressShowsWhoHoldsItAndTheLastNote()
    {
        var plan = _catalog.Plans.SavePlan("Login", "# Login");
        var claim = _catalog.Claims.Claim(plan.Id, new("login page, Codex"), "mcp:codex");
        _catalog.Claims.AddNote(plan.Id, "Form done, tests next", claimToken: claim.ClaimToken, actor: "mcp:codex");

        var report = Report(TimeSpan.FromHours(24));

        var working = Assert.Single(Group(report, null).InProgress);
        Assert.Equal((plan.Id, "mcp:codex", "Form done, tests next", false),
            (working.Id, working.Owner, working.LastNote, working.StaleClaim));
        var text = StandupFormatter.Markdown(report);
        Assert.Contains("# Standup since", text);
        Assert.Contains("### In progress", text);
        Assert.Contains("held by mcp:codex", text);
        Assert.Contains("  Last note: Form done, tests next", text);
    }

    [Fact]
    public void ExpiredClaimsAndIdlePlansAreStuck()
    {
        var expired = _catalog.Plans.SavePlan("Expired", "x");
        _catalog.Claims.Claim(expired.Id, new("session"), "mcp:codex");
        var idle = _catalog.Plans.SavePlan("Idle", "x");
        _catalog.Plans.SetStatus(idle.Id, "in_progress", idle.Revision, actor: "mcp:claude");
        Assert.Empty(Report(TimeSpan.FromHours(24)).Repositories.SelectMany(r => r.Stuck));

        _catalog.ExpireClaims();
        var stale = Assert.Single(Group(Report(TimeSpan.FromHours(24)), null).Stuck);
        Assert.Equal((expired.Id, true), (stale.Id, stale.StaleClaim));

        _clock.Set(_clock.GetUtcNow().AddDays(8));
        var stuck = Group(Report(TimeSpan.FromHours(24)), null).Stuck;
        Assert.Equal(new[] { expired.Id, idle.Id }, stuck.Select(p => p.Id).Order());
        var unheld = stuck.Single(p => p.Id == idle.Id);
        Assert.Null(unheld.Owner);
        Assert.False(unheld.StaleClaim);
    }

    [Fact]
    public void BlockedPlansNameWhatTheyWaitFor()
    {
        var api = _catalog.Plans.SavePlan("API", "x");
        var web = _catalog.Plans.SavePlan("Web", "x");
        _catalog.Relations.AddDependency(web.Id, api.Id);

        var blocked = Assert.Single(Group(Report(TimeSpan.FromHours(24)), null).Blocked);

        Assert.Equal(web.Id, blocked.Id);
        Assert.Equal(new[] { api.Id }, blocked.BlockedBy);
    }

    [Fact]
    public void TheRepositoryFilterKeepsOnlyThatRepository()
    {
        var docs = _catalog.Plans.SavePlan("Docs task", "x", NotesId);
        _catalog.Plans.SavePlan("Loose task", "x");

        var report = Report(TimeSpan.FromHours(24), NotesId);

        var only = Assert.Single(report.Repositories);
        Assert.Equal(("notes", docs.Id), (only.Repo, Assert.Single(only.Opened).Id));
    }

    [Fact]
    public void ReportingChangesNothing()
    {
        _catalog.Plans.SavePlan("Task", "x");
        var before = _catalog.Activity.Recent(includeReadsAndFound: true).Count;

        Report(TimeSpan.FromHours(24));
        Report(TimeSpan.FromDays(7), NotesId);

        Assert.Equal(before, _catalog.Activity.Recent(includeReadsAndFound: true).Count);
    }

    [Fact]
    public void AnEmptyStandupSaysSo()
    {
        Assert.Contains("Nothing to report.", StandupFormatter.Markdown(Report(TimeSpan.FromHours(24))));
    }

    [Fact]
    public void SinceTakesSpansAndDatesAndRefusesTheRest()
    {
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(now.AddHours(-24), StandupWindow.Parse("24h", now));
        Assert.Equal(now.AddDays(-7), StandupWindow.Parse("7d", now));
        Assert.Equal(new DateTimeOffset(new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Local)),
            StandupWindow.Parse("2026-12-14", now));
        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => StandupWindow.Parse("yesterday", now)).Code);
        Assert.Throws<PlanstashException>(() => StandupWindow.Parse("0h", now));
    }

    [Fact]
    public async Task TheToolAnswersWithTheReportAndHonoursAProfile()
    {
        var docs = _catalog.Plans.SavePlan("Docs task", "x", NotesId);
        _catalog.Plans.SavePlan("Loose task", "x");
        var repository = _catalog.Repositories.ListRepositories().Single(r => r.Name == "notes");
        _catalog.Profiles.Save(new("front", ProfileAccess.Read, false, false, [repository.Path]));

        var answer = await Call(await Connect(), "standup_summary", new { since = "24h" });
        var markdown = answer.GetProperty("markdown").GetString()!;
        Assert.Contains("Docs task", markdown);
        Assert.Contains("Loose task", markdown);

        var limited = await Call(await Connect("--profile", "front"), "standup_summary", new { since = "24h" });
        var scoped = limited.GetProperty("markdown").GetString()!;
        Assert.Contains("Docs task", scoped);
        Assert.DoesNotContain("Loose task", scoped);
        Assert.Equal(docs.Id, limited.GetProperty("repositories")[0].GetProperty("opened")[0].GetProperty("id").GetString());
    }

    private Task<McpClient> Connect(params string[] options) => McpClient.CreateAsync(
        new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "planstash.dll"), "mcp", .. options],
            EnvironmentVariables = new Dictionary<string, string?> { ["PLANSTASH_DB"] = Path.Combine(_temp, "planstash.db") },
        }),
        new McpClientOptions { ClientInfo = new Implementation { Name = "codex", Version = "1.0" } });

    private static async Task<JsonElement> Call(McpClient client, string tool, object arguments)
    {
        var values = JsonSerializer.SerializeToElement(arguments).EnumerateObject()
            .ToDictionary(p => p.Name, p => (object?)p.Value);
        var result = await client.CallToolAsync(tool, values);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.False(result.IsError ?? false, text);
        return JsonElement.Parse(text);
    }
}
