using System.Text.Json;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Core.Agents;

/// <summary>
/// Claude Code rewrites its settings file while running, so changes go through its own command.
/// The file is only read, to show the state.
/// </summary>
public sealed class ClaudeCodeIntegration(AgentLocations locations, IProcessRunner processes) : IAgentIntegration
{
    public string Name => "Claude Code";

    public string ConfigPath => Path.Combine(locations.Home, ".claude.json");

    public bool IsDetected() => locations.FindExecutable("claude") is not null;

    public AgentConnectionState State(string command)
    {
        try
        {
            if (!File.Exists(ConfigPath)) return AgentConnectionState.NotConnected;
            using var document = JsonDocument.Parse(File.ReadAllText(ConfigPath));
            if (!document.RootElement.TryGetProperty("mcpServers", out var servers)
                || !servers.TryGetProperty("planstash", out var entry))
                return AgentConnectionState.NotConnected;
            return entry.TryGetProperty("command", out var value) && value.GetString() == command
                ? AgentConnectionState.Connected
                : AgentConnectionState.OtherCommand;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return AgentConnectionState.Unreadable;
        }
    }

    public string? Profile()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return null;
            using var document = JsonDocument.Parse(File.ReadAllText(ConfigPath));
            return document.RootElement.TryGetProperty("mcpServers", out var servers)
                && servers.TryGetProperty("planstash", out var entry)
                && entry.TryGetProperty("args", out var args) && args.ValueKind == JsonValueKind.Array
                    ? ServerArguments.Profile(args.EnumerateArray().Select(a => a.GetString()).ToList())
                    : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public string Preview(string command, string? profile = null) =>
        $"claude mcp add --scope user planstash -- \"{command}\" {string.Join(' ', ServerArguments.For(profile ?? Profile()))}";

    public void Connect(string command, string? profile = null)
    {
        var claude = Executable();
        profile ??= Profile();
        // "add" does not replace an entry.
        if (State(command) is AgentConnectionState.OtherCommand or AgentConnectionState.Connected) Disconnect();
        processes.Run(claude, ["mcp", "add", "--scope", "user", "planstash", "--", command, .. ServerArguments.For(profile)]);
    }

    public void Disconnect() => processes.Run(Executable(), "mcp", "remove", "--scope", "user", "planstash");

    private string Executable() => locations.FindExecutable("claude") ?? throw new IOException("The claude command was not found.");
}
