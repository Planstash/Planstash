using Planstash.Desktop.Models;

namespace Planstash.Desktop.Abstractions;

/// <summary>Registers the Planstash MCP server in one agent tool.</summary>
public interface IAgentIntegration
{
    string Name { get; }

    /// <summary>The file that changes.</summary>
    string ConfigPath { get; }

    /// <summary>Whether the tool appears to be installed on this computer.</summary>
    bool IsDetected();

    AgentConnectionState State(string command);

    /// <summary>What <see cref="Connect"/> will add, shown to the user before it does.</summary>
    string Preview(string command);

    /// <summary>Adds or repoints the entry. Other settings are kept.</summary>
    void Connect(string command);

    void Disconnect();
}
