namespace Planstash.Desktop.Abstractions;

/// <summary>The MCP settings a user pastes into an agent.</summary>
public interface IAgentConfigProvider
{
    string Claude();

    string Codex();

    /// <summary>The names of the MCP tools.</summary>
    string Tools();

    /// <summary>The handoff routine, for a repository's agent instruction file.</summary>
    string Instructions();
}
