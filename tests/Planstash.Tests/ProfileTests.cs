using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Planstash.Core.Agents;
using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class ProfileTests : IDisposable
{
    private const string Command = "/opt/planstash";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-profiles-").FullName;
    private readonly TestCatalog _catalog;
    private readonly string _api;
    private readonly string _web;

    public ProfileTests()
    {
        var tracked = Path.Combine(_temp, "tracked");
        foreach (var name in new[] { "api", "web" })
        {
            Directory.CreateDirectory(Path.Combine(tracked, name, ".git"));
            Directory.CreateDirectory(Path.Combine(tracked, name, "plans"));
            File.WriteAllText(Path.Combine(tracked, name, "plans", "plan.md"), $"# {name} secret title\n\n- [ ] step\n");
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

    private void Save(string name, string access, string repository) =>
        _catalog.Profiles.Save(new(name, access, false, false,
            [_catalog.Repositories.ListRepositories().Single(r => r.Name == repository).Path]));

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
    public async Task AProfileShowsOnlyItsRepositories()
    {
        _catalog.Relations.AddDependency(_web, _api);
        Save("front", ProfileAccess.Manage, "web");
        await using var client = await Connect("--profile", "front");

        var repositories = await Call(client, "list_repositories", new { });
        Assert.Equal("web", Assert.Single(repositories.GetProperty("repositories").EnumerateArray()).GetProperty("name").GetString());

        var listed = await Call(client, "list_plans", new { query = "secret" });
        Assert.Equal(1, listed.GetProperty("total").GetInt32());
        Assert.Equal("not_found", await Error(client, "get_plan", new { id = _api }));
        Assert.Equal("not_found", await Error(client, "set_plan_status", new { id = _api, status = "closed", expected_revision = 1 }));
        Assert.Equal("not_found", await Error(client, "link_plans", new { id = _web, depends_on = _api }));
        Assert.Equal("forbidden", await Error(client, "save_plan", new { title = "Loose", markdown = "x" }));
        Assert.Empty(_catalog.Accesses.ListAccesses(_api));

        var detail = await Call(client, "get_plan", new { id = _web });
        var waited = Assert.Single(detail.GetProperty("dependencies").EnumerateArray());
        Assert.Equal(_api, waited.GetProperty("id").GetString());
        Assert.Equal("unknown", waited.GetProperty("status").GetString());
        Assert.DoesNotContain("api secret", detail.GetRawText());
    }

    [Fact]
    public async Task AWorkProfileWorksOnPlansButDoesNotManageThem()
    {
        Save("worker", ProfileAccess.Work, "web");
        await using var client = await Connect("--profile", "worker");

        Assert.Equal("forbidden", await Error(client, "set_plan_status", new { id = _web, status = "closed", expected_revision = 1 }));
        Assert.Equal("forbidden", await Error(client, "set_plan_details", new { id = _web, priority = "high" }));
        Assert.Equal("forbidden", await Error(client, "split_plan", new { id = _web, parts = new[] { new { title = "Part", markdown = "x" } } }));

        var token = (await Call(client, "claim_plan", new { id = _web, session_label = "web" })).GetProperty("claim_token").GetString();
        Assert.Equal("forbidden", await Error(client, "release_plan",
            new { id = _web, claim_token = token, note = "drop", status = "cancelled" }));
        var released = await Call(client, "release_plan", new { id = _web, claim_token = token, note = "done", status = "closed" });
        Assert.Equal("closed", released.GetProperty("status").GetString());
        Assert.Equal("mcp:worker/codex", _catalog.Plans.GetPlan(_web).History[0].Actor);
    }

    [Fact]
    public async Task TheDefaultProfileLimitsConnectionsThatNameNone()
    {
        Save("reader", ProfileAccess.Read, "web");
        _catalog.Profiles.SetDefault("reader");
        await using var client = await Connect();

        Assert.Equal("forbidden", await Error(client, "claim_plan", new { id = _web, session_label = "web" }));
        Assert.Equal("not_found", await Error(client, "get_plan", new { id = _api }));
        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => _catalog.Profiles.Delete("reader")).Code);
    }

    [Fact]
    public async Task AnUnknownProfileDoesNotStartTheServer() =>
        await Assert.ThrowsAnyAsync<Exception>(() => Connect("--profile", "nobody"));

    [Fact]
    public void ReconnectingAnAgentKeepsItsProfile()
    {
        var toml = Path.Combine(_temp, "config.toml");
        var json = Path.Combine(_temp, "config.json");
        foreach (var agent in new Core.Abstractions.IAgentIntegration[]
                 {
                     new CodexAgentIntegration(toml, () => true), new JsonAgentIntegration("Test", json, () => true),
                 })
        {
            agent.Connect("/old", "front");
            Assert.Equal(AgentConnectionState.OtherCommand, agent.State(Command));
            agent.Connect(Command);
            Assert.Equal(AgentConnectionState.Connected, agent.State(Command));
            Assert.Equal("front", agent.Profile());

            agent.Connect(Command, "");
            Assert.Null(agent.Profile());
            Assert.Equal(AgentConnectionState.Connected, agent.State(Command));
        }
    }
}
