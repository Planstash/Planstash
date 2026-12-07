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
        return JsonDocument.Parse(text).RootElement;
    }

    [Fact]
    public async Task TwoClientsShareOneCatalog()
    {
        await using var codex = await Connect("codex");
        await using var claude = await Connect("claude");
        Assert.Equal(["get_plan", "list_plans", "list_repositories", "save_plan", "set_plan_status"],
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
        var again = await Call(claude, "get_plan", new { id });
        Assert.Equal(["mcp:claude", "mcp:codex"],
            again.GetProperty("accesses").EnumerateArray().Select(a => a.GetProperty("actor").GetString()!));
    }
}
