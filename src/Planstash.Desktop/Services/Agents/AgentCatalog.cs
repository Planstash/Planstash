using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Models;

namespace Planstash.Desktop.Services.Agents;

/// <summary>The tools that can start a local MCP server. Web and mobile chats cannot.</summary>
public static class AgentCatalog
{
    public static IReadOnlyList<IAgentIntegration> Create(AgentLocations locations, IProcessRunner processes)
    {
        var home = locations.Home;
        var codex = locations.CodexHome is { Length: > 0 } custom ? custom : Path.Combine(home, ".codex");
        var claudeData = Path.Combine(locations.ApplicationData, "Claude");
        var gemini = Path.Combine(home, ".gemini");
        var antigravityConfig = Path.Combine(gemini, "config", "mcp_config.json");
        var geminiConfig = Path.Combine(gemini, "settings.json");

        bool App(string name) => Directory.Exists(Path.Combine(locations.Applications, name + ".app"));

        return
        [
            new CodexAgentIntegration(Path.Combine(codex, "config.toml"),
                () => Directory.Exists(codex) || App("ChatGPT") || App("Codex")),
            new JsonAgentIntegration("Claude Desktop", Path.Combine(claudeData, "claude_desktop_config.json"),
                () => Directory.Exists(claudeData) || App("Claude")),
            new ClaudeCodeIntegration(locations, processes),
            new JsonAgentIntegration("Antigravity", antigravityConfig,
                () => File.Exists(antigravityConfig) || Directory.Exists(Path.Combine(gemini, "antigravity")) || App("Antigravity")),
            new JsonAgentIntegration("Gemini CLI", geminiConfig,
                () => File.Exists(geminiConfig) || locations.FindExecutable("gemini") is not null),
        ];
    }
}
