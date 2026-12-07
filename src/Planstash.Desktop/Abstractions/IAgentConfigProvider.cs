namespace Planstash.Desktop.Abstractions;

/// <summary>The MCP settings a user pastes into an agent.</summary>
public interface IAgentConfigProvider
{
    string Claude();

    string Codex();

    /// <summary>The handoff routine, for a repository's agent instruction file.</summary>
    string Instructions();
}
