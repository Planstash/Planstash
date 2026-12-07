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

    public string Codex() => $"[mcp_servers.planstash]\ncommand = {Command()}\nargs = [\"mcp\"]";
}
