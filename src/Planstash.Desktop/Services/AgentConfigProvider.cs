using System.Text.Json;
using Planstash.Core.Abstractions;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services;

public sealed class AgentConfigProvider(IMcpBinaryInstaller installer) : IAgentConfigProvider
{
    /// <summary>The installed copy, or a placeholder until Planstash has been added to an agent.</summary>
    private string Command() =>
        // A JSON string literal is also a valid TOML basic string.
        JsonSerializer.Serialize(File.Exists(installer.InstalledPath) || installer.CanInstall
            ? installer.InstalledPath
            : "/absolute/path/to/planstash");

    public string Claude() =>
        $"{{ \"mcpServers\": {{ \"planstash\": {{\n    \"command\": {Command()},\n    \"args\": [\"mcp\"]\n}} }} }}";

    public string Instructions() => """
        ## Planstash handoff
        - Before working on a plan: get_plan with resume true (read "resume"), then claim_plan. Keep the claim_token.
        - After each meaningful step: add_plan_note (kind "progress") with the token.
        - Before you stop: release_plan with what was done, where you stopped and what is next.
        - If another session holds the plan, tell me; take it over only if I ask.
        """;

    public string Codex() => $"[mcp_servers.planstash]\ncommand = {Command()}\nargs = [\"mcp\"]";
}
