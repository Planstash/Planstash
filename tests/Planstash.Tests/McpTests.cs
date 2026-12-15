using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Planstash.Tests;

public sealed class McpTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-mcp-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private Task<McpClient> Connect(string name) => McpClient.CreateAsync(
        new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "planstash.dll"), "mcp"],
            EnvironmentVariables = new Dictionary<string, string?> { ["PLANSTASH_DB"] = Path.Combine(_temp, "planstash.db") },
        }),
        new McpClientOptions { ClientInfo = new Implementation { Name = name, Version = "1.0" } });

    private static async Task<JsonElement> Call(McpClient client, string tool, object arguments, bool expectError = false)
    {
        var values = JsonSerializer.SerializeToElement(arguments).EnumerateObject()
            .ToDictionary(p => p.Name, p => (object?)p.Value);
        var result = await client.CallToolAsync(tool, values);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True((result.IsError ?? false) == expectError, text);
        return JsonElement.Parse(text);
    }

    [Fact]
    public async Task SplitPlanMakesItsPartsOnceForARequestId()
    {
        await using var codex = await Connect("codex");
        var id = (await Call(codex, "save_plan", new { title = "Big", markdown = "## A\n\na\n\n## B\n\nb" })).GetProperty("id").GetString();
        object[] parts = [new { title = "A", heading = "A" }, new { title = "B", markdown = "# B\n\nb" }];

        var first = await Call(codex, "split_plan", new { id, parts, group_name = "Big work", chain = true, request_id = "s1" });
        var again = await Call(codex, "split_plan", new { id, parts, group_name = "Big work", chain = true, request_id = "s1" });

        var children = first.GetProperty("children").EnumerateArray().ToList();
        Assert.Equal(["A", "B"], children.Select(c => c.GetProperty("title").GetString()));
        Assert.Equal("Big work", children[1].GetProperty("group").GetString());
        Assert.Equal(children[0].GetProperty("id").GetString(), again.GetProperty("children")[0].GetProperty("id").GetString());
        Assert.Equal(3, (await Call(codex, "list_plans", new { })).GetProperty("total").GetInt32());

        Assert.Equal("conflict", (await Call(codex, "split_plan", new { id, parts = parts[..1], request_id = "s1" }, expectError: true))
            .GetProperty("error").GetString());
        Assert.Equal("invalid_input", (await Call(codex, "split_plan", new { id, parts = new[] { new { title = "X" } } }, expectError: true))
            .GetProperty("error").GetString());
    }

    [Fact]
    public async Task ListPlansCanShowTheArchive()
    {
        var database = Path.Combine(_temp, "planstash.db");
        using (var catalog = new TestCatalog(database))
        {
            var plan = catalog.Plans.SavePlan("Long done", "x");
            catalog.Plans.SetStatus(plan.Id, "closed", plan.Revision);
            catalog.AgeHistory(31);
        }
        await using var agent = await Connect("codex");

        Assert.Equal(0, (await Call(agent, "list_plans", new { })).GetProperty("total").GetInt32());
        var archive = await Call(agent, "list_plans", new { archived = true });
        Assert.True(archive.GetProperty("plans")[0].GetProperty("archived").GetBoolean());
    }

    [Fact]
    public async Task ClosingWarnsWhenTheVerifyCommandNeverRanAndMcpNeverRunsIt()
    {
        var marker = Path.Combine(_temp, "ran");
        var database = Path.Combine(_temp, "planstash.db");
        using (var catalog = new TestCatalog(database))
        {
            var plan = catalog.Plans.SavePlan("Login", $"---\nverify: touch {marker}\n---\n# Login");
            Assert.Equal(1, plan.Revision);
        }
        await using var agent = await Connect("codex");

        var before = await Call(agent, "get_plan", new { id = "PL-1" });
        Assert.Equal($"touch {marker}", before.GetProperty("verify").GetProperty("command").GetString());
        Assert.Equal(JsonValueKind.Null, before.GetProperty("verify").GetProperty("last").ValueKind);

        var closed = await Call(agent, "set_plan_status", new { id = "PL-1", status = "closed", expected_revision = 1 });
        Assert.Equal("closed", closed.GetProperty("status").GetString());
        Assert.Equal("Closed without a verify run. The user can check it with planstash verify PL-1; the MCP server never runs it.",
            closed.GetProperty("warning").GetString());

        // Closing and reading never execute the command.
        Assert.False(File.Exists(marker));
    }

    [Theory]
    [InlineData("closed", "Login form and validation are done. Tests pass. Nothing is left; the docs were updated as well.", false, true)]
    [InlineData("closed", "done", true, true)]
    [InlineData(null, "Login form and validation are done. Tests are next. Start in LoginTests, which is still empty.", false, false)]
    public async Task ReleasingAsClosedWarnsAboutTheVerifyCheck(string? status, string note, bool shortNote, bool unverified)
    {
        using (var catalog = new TestCatalog(Path.Combine(_temp, "planstash.db")))
            catalog.Plans.SavePlan("Login", "---\nverify: dotnet test\n---\n# Login");
        await using var agent = await Connect("codex");
        var token = (await Call(agent, "claim_plan", new { id = "PL-1", session_label = "login" })).GetProperty("claim_token").GetString();

        var released = await Call(agent, "release_plan", new { id = "PL-1", claim_token = token, note, status });

        var warning = released.TryGetProperty("warning", out var value) ? value.GetString() ?? "" : "";
        Assert.Equal(shortNote, warning.Contains("add_plan_note", StringComparison.Ordinal));
        Assert.Equal(unverified, warning.Contains("Closed without a verify run.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OneAgentContinuesWhereAnotherStopped()
    {
        await using var codex = await Connect("codex");
        await using var claude = await Connect("claude");
        Assert.Contains("claim_plan", claude.ServerInstructions);
        var id = (await Call(codex, "save_plan", new { title = "Login", markdown = "# Login" })).GetProperty("id").GetString();

        var claimed = await Call(codex, "claim_plan", new { id, session_label = "codex login", branch = "login" });
        var token = claimed.GetProperty("claim_token").GetString();
        var refused = await Call(claude, "claim_plan", new { id, session_label = "claude" }, expectError: true);
        Assert.Equal("claimed", refused.GetProperty("error").GetString());
        // The token is only ever given to the claimer.
        var seen = await Call(claude, "get_plan", new { id });
        Assert.DoesNotContain(token!, seen.GetRawText());
        Assert.Equal("codex login", seen.GetProperty("resume").GetProperty("claim").GetProperty("session_label").GetString());

        var released = await Call(codex, "release_plan", new { id, claim_token = token, note = "form done, validation next" });
        Assert.Contains("add_plan_note", released.GetProperty("warning").GetString());
        Assert.False(seen.GetProperty("plan").TryGetProperty("warning", out _));

        var resumed = await Call(claude, "get_plan", new { id });
        Assert.Equal("form done, validation next", resumed.GetProperty("resume").GetProperty("last_handoff").GetProperty("body").GetString());
        await Call(claude, "claim_plan", new { id, session_label = "claude" });
    }

    [Fact]
    public async Task GetPlanCanAlsoShowWhatToPickUp()
    {
        await using var codex = await Connect("codex");
        var id = (await Call(codex, "save_plan", new { title = "Login", markdown = "# Login" })).GetProperty("id").GetString();
        var token = (await Call(codex, "claim_plan", new { id, session_label = "codex login" })).GetProperty("claim_token").GetString();
        await Call(codex, "add_plan_note", new { id, body = "Wrote the form.", kind = "progress", claim_token = token });

        var plain = await Call(codex, "get_plan", new { id });
        Assert.False(plain.GetProperty("resume").TryGetProperty("work", out _));

        var resumed = await Call(codex, "get_plan", new { id, resume = true });
        var resume = resumed.GetProperty("resume");
        Assert.Equal("Wrote the form.", resume.GetProperty("work")[0].GetProperty("body").GetString());
        Assert.False(resume.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task OneAgentSeesWhatTheApiItWaitsForLeftBehind()
    {
        await using var codex = await Connect("codex");
        await using var claude = await Connect("claude");
        var api = (await Call(codex, "save_plan", new { title = "API", markdown = "x" })).GetProperty("id").GetString();
        var web = (await Call(claude, "save_plan", new { title = "Web", markdown = "x" })).GetProperty("id").GetString();

        await Call(claude, "link_plans", new { id = web, depends_on = api });
        var grouped = await Call(claude, "set_plan_details", new { id = web, priority = "high", group = "Payment" });
        Assert.Equal(api, grouped.GetProperty("blocked_by")[0].GetString());
        await Call(claude, "link_plans", new { id = api, depends_on = web }, expectError: true);

        await Call(codex, "set_plan_status", new { id = api, status = "closed", expected_revision = 1, note = "POST /pay is live" });

        var detail = await Call(claude, "get_plan", new { id = web });
        Assert.Equal(0, detail.GetProperty("plan").GetProperty("blocked_by").GetArrayLength());
        Assert.Equal("POST /pay is live", detail.GetProperty("dependencies")[0].GetProperty("closing_note").GetString());
        Assert.Equal(1, (await Call(claude, "list_plans", new { group = "Payment" })).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task APlanCanBeSavedFromATemplate()
    {
        await using var claude = await Connect("claude");
        async Task<string?> Saved(object arguments)
        {
            var id = (await Call(claude, "save_plan", arguments)).GetProperty("id").GetString();
            return (await Call(claude, "get_plan", new { id })).GetProperty("markdown").GetString();
        }

        Assert.StartsWith("## Checklist", await Saved(new { title = "Empty", template = "research" }));
        Assert.StartsWith("Move it.\n\n## Checklist", await Saved(new { title = "Move", markdown = "Move it.", template = "migration" }));

        var unknown = await Call(claude, "save_plan", new { title = "Bad", template = "chore" }, expectError: true);
        Assert.Equal("invalid_input", unknown.GetProperty("error").GetString());
        var neither = await Call(claude, "save_plan", new { title = "Bad" }, expectError: true);
        Assert.Equal("invalid_input", neither.GetProperty("error").GetString());
    }

    [Fact]
    public async Task LongPlansAreReadInPartsAndReadsAreLeftOutByDefault()
    {
        await using var claude = await Connect("claude");
        var id = (await Call(claude, "save_plan", new { title = "Long", markdown = "0123456789" })).GetProperty("id").GetString();

        var first = await Call(claude, "get_plan", new { id, max_chars = 4, include_history = false });
        Assert.Equal(("0123", 4), (first.GetProperty("markdown").GetString(), first.GetProperty("next_offset").GetInt32()));
        Assert.Equal(JsonValueKind.Null, first.GetProperty("reads").ValueKind);
        Assert.Equal(JsonValueKind.Null, first.GetProperty("history").ValueKind);

        var rest = await Call(claude, "get_plan", new { id, offset = 4 });
        Assert.Equal("456789", rest.GetProperty("markdown").GetString());
        Assert.Equal(JsonValueKind.Null, rest.GetProperty("next_offset").ValueKind);
    }

    [Fact]
    public async Task PromptsWalkThroughTheHandoffRoutine()
    {
        await using var claude = await Connect("claude");
        var prompts = await claude.ListPromptsAsync();
        Assert.Equal(["create_plan", "take_over_plan", "write_handoff"], prompts.Select(p => p.Name).Order());

        async Task<string> Get(string name, Dictionary<string, object?>? arguments = null)
        {
            var message = Assert.Single((await claude.GetPromptAsync(name, arguments)).Messages);
            Assert.Equal(Role.User, message.Role);
            return Assert.IsType<TextContentBlock>(message.Content).Text;
        }

        var takeOver = await Get("take_over_plan", new() { ["id"] = "PL-7" });
        Assert.Contains("get_plan with id \"PL-7\"", takeOver);
        Assert.Contains("claim_plan", takeOver);
        Assert.Contains("resume", takeOver);
        Assert.Contains("release_plan", await Get("write_handoff"));
        Assert.Contains("the plan PL-7", await Get("write_handoff", new() { ["id"] = "PL-7" }));
        var create = await Get("create_plan", new() { ["goal"] = "Add dark mode" });
        Assert.Contains("save_plan", create);
        Assert.Contains("Add dark mode", create);
    }

    [Fact]
    public async Task TwoClientsShareOneCatalog()
    {
        await using var codex = await Connect("codex");
        await using var claude = await Connect("claude");
        Assert.Equal(["add_plan_note", "ask_user", "claim_plan", "get_plan", "link_plans", "list_decisions", "list_plans", "list_repositories", "next_plan", "release_plan", "save_plan",
            "set_plan_details", "set_plan_status", "split_plan", "standup_summary", "update_plan"],
            (await claude.ListToolsAsync()).Select(t => t.Name).Order());

        var saved = await Call(codex, "save_plan", new { title = "Research", markdown = "# Notes", request_id = "a" });
        var id = saved.GetProperty("id").GetString();

        var listed = await Call(claude, "list_plans", new { status = new[] { "open" } });
        Assert.Equal(id, listed.GetProperty("plans")[0].GetProperty("id").GetString());

        await Call(claude, "set_plan_status", new { id, status = "closed", expected_revision = 1, note = "done" });
        var stale = await Call(codex, "set_plan_status", new { id, status = "open", expected_revision = 1 }, expectError: true);
        Assert.Equal("conflict", stale.GetProperty("error").GetString());

        var detail = await Call(codex, "get_plan", new { id });
        Assert.Equal("closed", detail.GetProperty("plan").GetProperty("status").GetString());
        Assert.Equal("mcp:claude", detail.GetProperty("history")[0].GetProperty("actor").GetString());
        Assert.Equal(2, detail.GetProperty("history").GetArrayLength());

        // Each content read is recorded with the client that made it; listing is not a read.
        var again = await Call(claude, "get_plan", new { id, include_reads = true });
        Assert.Equal(["mcp:claude", "mcp:codex"],
            again.GetProperty("reads").EnumerateArray().Select(a => a.GetProperty("actor").GetString()!));
    }

    [Fact]
    public async Task ASimilarPlanIsSavedWithAHintAndACloseOneCanBeRefused()
    {
        await using var claude = await Connect("claude");
        const string login = "Users bounce between /login and /dashboard after the session cookie expires. Clear the stale cookie and redirect once.";
        var first = (await Call(claude, "save_plan", new { title = "Fix login redirect loop", markdown = login })).GetProperty("id").GetString();
        Assert.False((await Call(claude, "list_plans", new { })).GetProperty("plans")[0].TryGetProperty("similar_plans", out _));

        var saved = await Call(claude, "save_plan", new { title = "Fix login redirect loop", markdown = login + " Then log it." });

        Assert.NotEqual(first, saved.GetProperty("id").GetString());
        Assert.Equal(first, saved.GetProperty("similar_plans")[0].GetProperty("id").GetString());
        Assert.Equal("open", saved.GetProperty("similar_plans")[0].GetProperty("status").GetString());
        Assert.Contains("update_plan", saved.GetProperty("hint").GetString());

        var refused = await Call(claude, "save_plan", new { title = "Fix login redirect loop", markdown = login, if_similar = "reject" }, expectError: true);
        Assert.Equal("duplicate_suspected", refused.GetProperty("error").GetString());
        Assert.Contains(first, refused.GetProperty("similar_plans").EnumerateArray().Select(s => s.GetProperty("id").GetString()));
        Assert.Equal(2, (await Call(claude, "list_plans", new { })).GetProperty("total").GetInt32());

        var unknown = await Call(claude, "save_plan", new { title = "Other", markdown = "x", if_similar = "maybe" }, expectError: true);
        Assert.Equal("invalid_input", unknown.GetProperty("error").GetString());
    }

    [Fact]
    public async Task ARetryOfAKnownRequestIsNotRefusedAndAClosedPlanIsNotCompared()
    {
        await using var claude = await Connect("claude");
        var first = (await Call(claude, "save_plan", new { title = "Fix login", markdown = "Users bounce between login and dashboard.", request_id = "r1" })).GetProperty("id").GetString();

        var retry = await Call(claude, "save_plan", new { title = "Fix login", markdown = "Users bounce between login and dashboard.", request_id = "r1", if_similar = "reject" });
        Assert.Equal(first, retry.GetProperty("id").GetString());

        await Call(claude, "set_plan_status", new { id = first, status = "closed", expected_revision = 1, note = "done" });
        var again = await Call(claude, "save_plan", new { title = "Fix login", markdown = "Users bounce between login and dashboard." });
        Assert.False(again.TryGetProperty("similar_plans", out _));
    }

    [Fact]
    public async Task AStaleUpdateIsRefusedAndRepositoriesReportTheirFreshness()
    {
        await using var claude = await Connect("claude");
        var id = (await Call(claude, "save_plan", new { title = "Draft", markdown = "one" })).GetProperty("id").GetString();
        await Call(claude, "update_plan", new { id, markdown = "two", expected_revision = 1 });

        var refused = await Call(claude, "update_plan", new { id, markdown = "three", expected_revision = 1 }, expectError: true);

        Assert.Equal(("conflict", 2), (refused.GetProperty("error").GetString(), refused.GetProperty("current_revision").GetInt32()));
        await Call(claude, "add_plan_note", new { id, body = "half way", kind = "progress" });
        Directory.CreateDirectory(Path.Combine(_temp, "code"));
        using (var catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"))) catalog.Scans.Scan(Path.Combine(_temp, "code"));
        Assert.False((await Call(claude, "list_repositories", new { })).GetProperty("stale").GetBoolean());
    }
}
