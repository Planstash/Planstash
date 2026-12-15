using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Planstash.Core.Agents;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Desktop.Resources;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class DecisionTests : IDisposable
{
    private const string Command = "/opt/planstash";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-decisions-").FullName;
    private readonly TestCatalog _catalog;
    private readonly string _api;
    private readonly string _web;

    public DecisionTests()
    {
        var tracked = Path.Combine(_temp, "tracked");
        foreach (var name in new[] { "api", "web" })
        {
            Directory.CreateDirectory(Path.Combine(tracked, name, ".git"));
            Directory.CreateDirectory(Path.Combine(tracked, name, "plans"));
            File.WriteAllText(Path.Combine(tracked, name, "plans", "plan.md"), $"# {name} plan\n\n- [ ] step\n");
        }
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(tracked);
        _api = _catalog.Plans.AllPlans().Single(p => p.Repo == "api").Id;
        _web = _catalog.Plans.AllPlans().Single(p => p.Repo == "web").Id;
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private void Decide(string id, string body) => _catalog.Claims.AddNote(id, body, NoteKind.Decision);

    private long RepositoryId(string name) => _catalog.Repositories.ListRepositories().Single(r => r.Name == name).Id;

    [Fact]
    public void DecisionsAreListedNewestFirstAcrossRepositoriesWithoutProgressNotes()
    {
        Decide(_api, "Use Postgres for storage");
        _catalog.Claims.AddNote(_api, "Halfway through the migration", NoteKind.Progress);
        Decide(_web, "Keep the old banner until launch");
        Decide(_api, "Use UTC everywhere");

        var page = _catalog.Decisions.ListDecisions();

        Assert.Equal(3, page.Total);
        Assert.Equal(new[] { "Use UTC everywhere", "Keep the old banner until launch", "Use Postgres for storage" },
            page.Decisions.Select(d => d.Body));
        Assert.Equal(new[] { _api, _web, _api }, page.Decisions.Select(d => d.PlanId));
        Assert.Equal(new[] { "api", "web", "api" }, page.Decisions.Select(d => d.Repo));
        Assert.Equal(new[] { "api plan", "web plan", "api plan" }, page.Decisions.Select(d => d.PlanTitle));
        Assert.All(page.Decisions, d => Assert.Equal("user", d.Actor));
        Assert.All(page.Decisions, d => Assert.Null(d.SupersededAt));
    }

    [Fact]
    public void AnEmptySearchIsNotShownAsNoDecisionsYet()
    {
        var model = new DecisionsViewModel(_catalog.Decisions, _catalog.Repositories);
        model.Refresh();
        Assert.True(model.HasNone);
        Assert.Equal(Strings.NoDecisions, model.EmptyText);

        Decide(_api, "Use Postgres for storage");
        model.Refresh();
        Assert.False(model.HasNone);

        model.Query = "GraphQL";
        Assert.True(model.HasNone);
        Assert.Equal(Strings.NoMatchingDecisions, model.EmptyText);
    }

    [Fact]
    public void ARepositoryListsOnlyItsDecisions()
    {
        Decide(_api, "Use Postgres for storage");
        Decide(_web, "Keep the old banner until launch");

        var page = _catalog.Decisions.ListDecisions(repoId: RepositoryId("web"));

        Assert.Equal("Keep the old banner until launch", Assert.Single(page.Decisions).Body);
    }

    [Fact]
    public void ASupersededDecisionIsHiddenUntilAskedFor()
    {
        Decide(_api, "Use Postgres");
        Decide(_api, "Use SQLite");
        var older = _catalog.Decisions.ListDecisions().Decisions.Single(d => d.Body == "Use Postgres");

        _catalog.Decisions.SetSuperseded(older.NoteId, true);

        Assert.Equal("Use SQLite", Assert.Single(_catalog.Decisions.ListDecisions().Decisions).Body);
        var superseded = Assert.Single(_catalog.Decisions.ListDecisions(filter: DecisionFilter.Superseded).Decisions);
        Assert.Equal("Use Postgres", superseded.Body);
        Assert.NotNull(superseded.SupersededAt);
        Assert.Equal(2, _catalog.Decisions.ListDecisions(filter: DecisionFilter.All).Total);

        _catalog.Decisions.SetSuperseded(older.NoteId, false);

        Assert.Equal(2, _catalog.Decisions.ListDecisions().Total);
        Assert.Equal(0, _catalog.Decisions.ListDecisions(filter: DecisionFilter.Superseded).Total);
    }

    [Fact]
    public void QueryFindsTheDecisionTextAndThePlan()
    {
        Decide(_api, "Use Postgres for storage");
        Decide(_web, "Keep the banner");

        Assert.Equal("Use Postgres for storage", Assert.Single(_catalog.Decisions.ListDecisions(query: "postgres").Decisions).Body);
        Assert.Equal("Keep the banner", Assert.Single(_catalog.Decisions.ListDecisions(query: "web plan").Decisions).Body);
        Assert.Equal(0, _catalog.Decisions.ListDecisions(query: "nothing like this").Total);
    }

    [Fact]
    public void PagesFollowTheCursorNewestFirst()
    {
        for (var i = 1; i <= 3; i++) Decide(_api, $"Decision {i}");
        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var page = _catalog.Decisions.ListDecisions(limit: 2, cursor: cursor);
            seen.AddRange(page.Decisions.Select(d => d.Body));
            cursor = page.NextCursor;
        } while (cursor is not null);

        Assert.Equal(new[] { "Decision 3", "Decision 2", "Decision 1" }, seen);
        Assert.Throws<PlanstashException>(() => _catalog.Decisions.ListDecisions(limit: 0));
        Assert.Throws<PlanstashException>(() => _catalog.Decisions.ListDecisions(cursor: "soon"));
    }

    private Task<McpClient> Connect(params string[] options) => McpClient.CreateAsync(
        new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "planstash.dll"), "mcp", .. options],
            EnvironmentVariables = new Dictionary<string, string?> { ["PLANSTASH_DB"] = Path.Combine(_temp, "planstash.db") },
        }),
        new McpClientOptions { ClientInfo = new Implementation { Name = "codex", Version = "1.0" } });

    private static async Task<JsonElement> Call(McpClient client, string tool, object arguments, bool expectError = false)
    {
        var values = JsonSerializer.SerializeToElement(arguments).EnumerateObject()
            .ToDictionary(p => p.Name, p => (object?)p.Value);
        var result = await client.CallToolAsync(tool, values);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True((result.IsError ?? false) == expectError, text);
        return JsonElement.Parse(text);
    }

    private static async Task<string?> Error(McpClient client, string tool, object arguments) =>
        (await Call(client, tool, arguments, expectError: true)).GetProperty("error").GetString();

    [Fact]
    public async Task ListDecisionsFindsTheRepositoryOfAPath()
    {
        Decide(_api, "Use Postgres for storage");
        Decide(_web, "Keep the banner");
        var webFolder = Path.Combine(_temp, "tracked", "web");
        await using var client = await Connect();

        var listed = await Call(client, "list_decisions", new { path = webFolder });

        Assert.Equal("web", listed.GetProperty("repository").GetProperty("name").GetString());
        Assert.Equal(1, listed.GetProperty("total").GetInt32());
        Assert.Equal("Keep the banner", Assert.Single(listed.GetProperty("decisions").EnumerateArray()).GetProperty("body").GetString());
        Assert.Equal("invalid_input", await Error(client, "list_decisions", new { path = webFolder, repo_id = RepositoryId("api") }));
        Assert.Equal("invalid_input", await Error(client, "list_decisions", new { state = "bogus" }));
    }

    [Fact]
    public async Task AProfileSeesOnlyTheDecisionsOfItsRepositories()
    {
        Decide(_api, "Use Postgres for storage");
        Decide(_web, "Keep the banner");
        _catalog.Profiles.Save(new("front", ProfileAccess.Manage, false, false,
            [_catalog.Repositories.ListRepositories().Single(r => r.Name == "web").Path]));
        await using var client = await Connect("--profile", "front");

        var everything = await Call(client, "list_decisions", new { state = "all" });

        Assert.Equal(1, everything.GetProperty("total").GetInt32());
        Assert.Equal("Keep the banner", Assert.Single(everything.GetProperty("decisions").EnumerateArray()).GetProperty("body").GetString());
        Assert.Equal(0, (await Call(client, "list_decisions", new { repo_id = RepositoryId("api") })).GetProperty("total").GetInt32());
    }
}
