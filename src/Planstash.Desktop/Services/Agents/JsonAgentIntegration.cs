using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Models;

namespace Planstash.Desktop.Services.Agents;

/// <summary>Tools that keep servers under "mcpServers" in a JSON file: Claude Desktop, Antigravity, Gemini CLI.</summary>
public sealed class JsonAgentIntegration(string name, string configPath, Func<bool> detect) : IAgentIntegration
{
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Name => name;

    public string ConfigPath => configPath;

    public bool IsDetected() => detect();

    public AgentConnectionState State(string command)
    {
        try
        {
            if (Load().Servers?["planstash"] is not { } entry) return AgentConnectionState.NotConnected;
            var matches = entry["command"]?.GetValue<string>() == command
                && entry["args"] is JsonArray { Count: 1 } args && args[0]?.GetValue<string>() == "mcp";
            return matches ? AgentConnectionState.Connected : AgentConnectionState.OtherCommand;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                                      or InvalidOperationException or ArgumentException)
        {
            return AgentConnectionState.Unreadable;
        }
    }

    public string Preview(string command) =>
        new JsonObject { ["mcpServers"] = new JsonObject { ["planstash"] = Entry(new JsonObject(), command) } }.ToJsonString(Indented);

    public void Connect(string command)
    {
        RequireEditable(command);
        var (root, servers) = Load();
        if (servers is null) root["mcpServers"] = servers = new JsonObject();
        if (servers["planstash"] is JsonObject existing) Entry(existing, command);
        else servers["planstash"] = Entry(new JsonObject(), command);
        ConfigFile.Write(configPath, root.ToJsonString(Indented) + "\n");
    }

    public void Disconnect()
    {
        RequireEditable("");
        var (root, servers) = Load();
        if (servers?.Remove("planstash") == true) ConfigFile.Write(configPath, root.ToJsonString(Indented) + "\n");
    }

    private void RequireEditable(string command)
    {
        if (State(command) == AgentConnectionState.Unreadable)
            throw new IOException($"{configPath} cannot be edited safely.");
    }

    // Keys the user added to the entry, such as env, are kept.
    private static JsonObject Entry(JsonObject entry, string command)
    {
        entry["command"] = command;
        entry["args"] = new JsonArray("mcp");
        return entry;
    }

    private (JsonObject Root, JsonObject? Servers) Load()
    {
        var text = ConfigFile.Read(configPath);
        // Comments make parsing fail on purpose: rewriting the file would lose them.
        var node = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text);
        var root = node as JsonObject ?? throw new JsonException("The settings file is not a JSON object.");
        var servers = root["mcpServers"];
        if (servers is not (null or JsonObject)) throw new JsonException("mcpServers is not an object.");
        return (root, (JsonObject?)servers);
    }
}
