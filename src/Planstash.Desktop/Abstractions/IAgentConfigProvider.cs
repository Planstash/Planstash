namespace Planstash.Desktop.Abstractions;

/// <summary>The MCP settings a user pastes into an agent.</summary>
public interface IAgentConfigProvider
{
    string Claude();

    string Codex();
}
