using System.Text.Json;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services;

public sealed class AgentConfigProvider : IAgentConfigProvider
{
    /// <summary>The command-line binary shipped next to the app, or a placeholder when running from source.</summary>
    private static string Command()
    {
        var path = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "planstash.exe" : "planstash");
        // A JSON string literal is also a valid TOML basic string.
        return JsonSerializer.Serialize(File.Exists(path) ? path : "/absolute/path/to/planstash");
    }

    public string Claude() =>
        $"{{ \"mcpServers\": {{ \"planstash\": {{\n    \"command\": {Command()},\n    \"args\": [\"mcp\"]\n}} }} }}";

    public string Instructions() => """
        ## Planstash handoff
        - Before working on a plan: get_plan (read "resume"), then claim_plan. Keep the claim_token.
        - After each meaningful step: add_plan_note (kind "progress") with the token.
        - Before you stop: release_plan with what was done, where you stopped and what is next.
        - If another session holds the plan, tell me; take it over only if I ask.
        """;

    public string Codex() => $"[mcp_servers.planstash]\ncommand = {Command()}\nargs = [\"mcp\"]";
}
