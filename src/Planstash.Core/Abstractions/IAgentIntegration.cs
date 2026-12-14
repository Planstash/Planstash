using Planstash.Core.Models;

namespace Planstash.Core.Abstractions;

/// <summary>Registers the Planstash MCP server in one agent tool.</summary>
public interface IAgentIntegration
{
    string Name { get; }

    /// <summary>The file that changes.</summary>
    string ConfigPath { get; }

    /// <summary>Whether the tool appears to be installed on this computer.</summary>
    bool IsDetected();

    AgentConnectionState State(string command);

    /// <summary>The profile the entry starts the server with, or null.</summary>
    string? Profile();

    /// <summary>What <see cref="Connect"/> will add, shown to the user before it does.</summary>
    string Preview(string command, string? profile = null);

    /// <summary>
    /// Adds or repoints the entry. Other settings are kept. A null profile keeps the one in the entry, so that
    /// reconnecting never lifts a restriction; an empty one removes it.
    /// </summary>
    void Connect(string command, string? profile = null);

    void Disconnect();
}
