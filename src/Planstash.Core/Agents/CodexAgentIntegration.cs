using System.Text.Json;
using System.Text.RegularExpressions;
using Planstash.Core.Abstractions;
using Planstash.Core.Models;

namespace Planstash.Core.Agents;

/// <summary>
/// Codex (CLI and the ChatGPT desktop app) keeps servers in a TOML file. Only the lines of the
/// [mcp_servers.planstash] table are touched; forms this editor does not understand are left alone.
/// </summary>
public sealed partial class CodexAgentIntegration(string configPath, Func<bool> detect) : IAgentIntegration
{
    private const string Table = "mcp_servers.planstash";

    public string Name => "Codex (ChatGPT)";

    public string ConfigPath => configPath;

    public bool IsDetected() => detect();

    [GeneratedRegex(@"^\s*\[\[?\s*([^\]]+?)\s*\]\]?\s*(#.*)?$")]
    private static partial Regex Header();

    [GeneratedRegex(@"^\s*(mcp_servers\s*=|(mcp_servers\s*\.\s*)?[""']?planstash[""']?\s*[.=])")]
    private static partial Regex OtherForm();

    [GeneratedRegex(@"^\s*command\s*=\s*(""(?:[^""\\]|\\.)*""|'[^']*')\s*(#.*)?$")]
    private static partial Regex CommandLine();

    [GeneratedRegex(@"^\s*args\s*=\s*\[[^\]]*\]\s*(#.*)?$")]
    private static partial Regex ArgsLine();

    [GeneratedRegex(@"""((?:[^""\\]|\\.)*)""|'([^']*)'")]
    private static partial Regex StringLiteral();

    public string? Profile()
    {
        try
        {
            var lines = Load();
            var (start, end) = Find(lines);
            return start < 0 ? null : ServerArguments.Profile(Arguments(lines[(start + 1)..end]));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<string?> Arguments(string[] body)
    {
        if (body.FirstOrDefault(l => ArgsLine().IsMatch(l)) is not { } line) return [];
        var open = line.IndexOf('[', StringComparison.Ordinal);
        var array = line[open..line.IndexOf(']', open)];
        return StringLiteral().Matches(array)
            .Select(m => (string?)(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value))
            .ToList();
    }

    public AgentConnectionState State(string command)
    {
        try
        {
            var lines = Load();
            var (start, end) = Find(lines);
            if (start < 0) return AgentConnectionState.NotConnected;

            var body = lines[(start + 1)..end];
            var value = body.Select(l => CommandLine().Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
            var parsed = value is null ? null : value[0] == '\'' ? value[1..^1] : JsonSerializer.Deserialize<string>(value);
            return parsed == command && ServerArguments.Valid(Arguments(body))
                ? AgentConnectionState.Connected
                : AgentConnectionState.OtherCommand;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            return AgentConnectionState.Unreadable;
        }
    }

    // A JSON string literal is also a valid TOML basic string.
    public string Preview(string command, string? profile = null) =>
        $"[{Table}]\ncommand = {JsonSerializer.Serialize(command)}\n{ArgumentsLine(profile ?? Profile())}";

    private static string ArgumentsLine(string? profile) =>
        $"args = [{string.Join(", ", ServerArguments.For(profile).Select(a => JsonSerializer.Serialize(a)))}]";

    public void Connect(string command, string? profile = null)
    {
        profile ??= Profile();
        var lines = Load().ToList();
        var (start, end) = Find([.. lines]);
        if (start < 0)
        {
            while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1])) lines.RemoveAt(lines.Count - 1);
            if (lines.Count > 0) lines.Add("");
            lines.AddRange(Preview(command, profile ?? "").Split('\n'));
            lines.Add("");
        }
        else
        {
            Set(lines, start, ref end, "args", ArgumentsLine(profile));
            Set(lines, start, ref end, "command", $"command = {JsonSerializer.Serialize(command)}");
        }
        ConfigFile.Write(configPath, string.Join('\n', lines));
    }

    public void Disconnect()
    {
        var lines = Load().ToList();
        var removed = false;
        // The table and any sub-tables of it, such as .env.
        for (var i = 0; i < lines.Count;)
        {
            if (Header().Match(lines[i]) is not { Success: true } header || !IsOurs(header.Groups[1].Value))
            {
                i++;
                continue;
            }
            var end = i + 1;
            while (end < lines.Count && !Header().IsMatch(lines[end])) end++;
            // Blank lines and comments just before the next table belong to that table.
            while (end > i + 1 && (string.IsNullOrWhiteSpace(lines[end - 1]) || lines[end - 1].TrimStart().StartsWith('#'))) end--;
            lines.RemoveRange(i, end - i);
            if (i > 0 && i < lines.Count && string.IsNullOrWhiteSpace(lines[i - 1]) && string.IsNullOrWhiteSpace(lines[i]))
                lines.RemoveAt(i);
            removed = true;
        }
        if (removed) ConfigFile.Write(configPath, string.Join('\n', lines));
    }

    private static void Set(List<string> lines, int start, ref int end, string key, string replacement)
    {
        for (var i = start + 1; i < end; i++)
        {
            if (!lines[i].TrimStart().StartsWith(key, StringComparison.Ordinal)) continue;
            // An array continued over several lines is not something this editor rewrites.
            if (key == "args" && !ArgsLine().IsMatch(lines[i])) throw new IOException("args spans several lines; edit it by hand.");
            lines[i] = replacement;
            return;
        }
        lines.Insert(start + 1, replacement);
        end++;
    }

    private static string Normalize(string header) =>
        header.Replace("\"", "", StringComparison.Ordinal).Replace("'", "", StringComparison.Ordinal)
            .Replace(" ", "", StringComparison.Ordinal);

    private static bool IsOurs(string header) =>
        Normalize(header) == Table || Normalize(header).StartsWith(Table + ".", StringComparison.Ordinal);

    private string[] Load()
    {
        var text = ConfigFile.Read(configPath);
        // Multi-line strings could contain lines that look like tables.
        if (text.Contains("\"\"\"", StringComparison.Ordinal) || text.Contains("'''", StringComparison.Ordinal))
            throw new IOException($"{configPath} cannot be edited safely.");

        var lines = text.Split('\n');
        var table = "";
        var subTableOnly = false;
        var hasTable = false;
        foreach (var line in lines)
        {
            if (Header().Match(line) is { Success: true } header)
            {
                table = Normalize(header.Groups[1].Value);
                hasTable |= table == Table;
                subTableOnly |= table.StartsWith(Table + ".", StringComparison.Ordinal);
            }
            else if (table is "" or "mcp_servers" && OtherForm().IsMatch(line))
            {
                throw new IOException($"{configPath} declares the server in a form that is not edited automatically.");
            }
        }
        return subTableOnly && !hasTable ? throw new IOException($"{configPath} cannot be edited safely.") : lines;
    }

    private static (int Start, int End) Find(string[] lines)
    {
        var start = Array.FindIndex(lines, l => Header().Match(l) is { Success: true } h && Normalize(h.Groups[1].Value) == Table);
        if (start < 0) return (-1, -1);
        var end = Array.FindIndex(lines, start + 1, l => Header().IsMatch(l));
        return (start, end < 0 ? lines.Length : end);
    }
}
