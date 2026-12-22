using System.Reflection;
using ModelContextProtocol.Server;
using Planstash.Cli.Mcp;
using Planstash.Core.Abstractions;
using Planstash.Core.Agents;
using Planstash.Core.Models;
using Planstash.Desktop.Abstractions;
using Planstash.Desktop.Services;

namespace Planstash.Tests;

public sealed class AgentIntegrationTests : IDisposable
{
    private const string Command = "/Users/x/Library/Application Support/Planstash/bin/planstash";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-agents-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private string Put(string name, string content)
    {
        var path = Path.Combine(_temp, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string[] Backups(string path) => Directory.GetFiles(_temp, Path.GetFileName(path) + ".planstash-backup-*");

    private static CodexAgentIntegration Codex(string path) => new(path, () => true);

    private static JsonAgentIntegration Json(string path) => new("Test", path, () => true);

    [Fact]
    public void CodexAddsAndRemovesOnlyItsOwnTable()
    {
        const string original = "model = \"x\"\n\n[mcp_servers.other]\ncommand = \"a\"\n\n# projects\n[projects.\"/p\"]\ntrust_level = \"trusted\"\n";
        var path = Put("config.toml", original);
        var codex = Codex(path);

        Assert.Equal(AgentConnectionState.NotConnected, codex.State(Command));
        codex.Connect(Command);
        Assert.Equal(AgentConnectionState.Connected, codex.State(Command));
        Assert.StartsWith(original, File.ReadAllText(path));
        Assert.Equal(original, File.ReadAllText(Assert.Single(Backups(path))));

        codex.Disconnect();
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void CodexRepointsAnEntryAndKeepsTheUsersKeys()
    {
        var path = Put("config.toml",
            "[mcp_servers.planstash]\ncommand = '/old/planstash'\nargs = [\"mcp\"]\nstartup_timeout_sec = 20\n\n[mcp_servers.planstash.env]\nA = \"1\"\n\n[desktop]\nx = 1\n");
        var codex = Codex(path);

        Assert.Equal(AgentConnectionState.OtherCommand, codex.State(Command));
        codex.Connect(Command);
        Assert.Equal(AgentConnectionState.Connected, codex.State(Command));
        Assert.Contains("startup_timeout_sec = 20", File.ReadAllText(path));

        codex.Disconnect();
        Assert.Equal("[desktop]\nx = 1\n", File.ReadAllText(path).TrimStart('\n'));
    }

    [Theory]
    [InlineData("mcp_servers.planstash.command = \"a\"\n")]
    [InlineData("[mcp_servers]\nplanstash = { command = \"a\" }\n")]
    [InlineData("note = \"\"\"\n[mcp_servers.planstash]\n\"\"\"\n")]
    public void CodexLeavesFormsItCannotEditAlone(string content)
    {
        var path = Put("config.toml", content);

        Assert.Equal(AgentConnectionState.Unreadable, Codex(path).State(Command));
        Assert.Throws<IOException>(() => Codex(path).Connect(Command));
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void JsonKeepsOtherSettingsAndHandlesAnEmptyFile()
    {
        var path = Put("config.json", "{ \"theme\": \"koyu\", \"mcpServers\": { \"other\": { \"command\": \"a\" } } }");
        var json = Json(path);

        json.Connect(Command);
        Assert.Equal(AgentConnectionState.Connected, json.State(Command));
        json.Disconnect();
        var text = File.ReadAllText(path);
        Assert.Contains("\"koyu\"", text);
        Assert.Contains("\"other\"", text);
        Assert.DoesNotContain("planstash", text);

        var empty = Put("empty.json", "");
        Json(empty).Connect(Command);
        Assert.Equal(AgentConnectionState.Connected, Json(empty).State(Command));
    }

    [Fact]
    public void JsonWithCommentsIsNotRewritten()
    {
        const string content = "{\n  // mine\n  \"a\": 1\n}";
        var path = Put("config.json", content);

        Assert.Equal(AgentConnectionState.Unreadable, Json(path).State(Command));
        Assert.Throws<IOException>(() => Json(path).Connect(Command));
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void OnlyTheLastFiveSettingsBackupsAreKept()
    {
        var path = Put("config.json", "{}");
        for (var i = 0; i < 8; i++) Json(path).Connect($"/bin/{i}");

        Assert.Equal(5, Backups(path).Length);
    }

    [Fact]
    public void WritingKeepsTheFilePermissions()
    {
        if (OperatingSystem.IsWindows()) return;
        var path = Put("config.json", "{}");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        Json(path).Connect(Command);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    private sealed class RecordingRunner : IProcessRunner
    {
        public List<string> Calls { get; } = [];

        public ProcessResult Capture(string program, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout) =>
            throw new NotSupportedException();

        public string Run(string program, params string[] arguments)
        {
            Calls.Add(string.Join(' ', arguments));
            return "";
        }
    }

    [Fact]
    public void ClaudeCodeGoesThroughItsOwnCommand()
    {
        Directory.CreateDirectory(Path.Combine(_temp, ".local", "bin"));
        Put(Path.Combine(".local", "bin", OperatingSystem.IsWindows() ? "claude.exe" : "claude"), "");
        Put(".claude.json", "{\"mcpServers\":{\"planstash\":{\"command\":\"/old\"}}}");
        var runner = new RecordingRunner();
        var claude = new ClaudeCodeIntegration(new AgentLocations(_temp, _temp, _temp, null, null), runner);

        claude.Connect(Command);

        Assert.Equal(["mcp remove --scope user planstash", $"mcp add --scope user planstash -- {Command} mcp"], runner.Calls);
    }

    [Fact]
    public void TheInstalledBinaryFollowsANewerShippedOne()
    {
        var shipped = Put("shipped", "v1");
        var installed = Path.Combine(_temp, "bin", "planstash");
        var installer = new McpBinaryInstaller(shipped, installed);

        installer.RefreshIfInstalled();
        Assert.False(File.Exists(installed));

        installer.Install();
        File.WriteAllText(shipped, "v2");
        File.SetLastWriteTimeUtc(shipped, DateTime.UtcNow.AddMinutes(1));
        installer.RefreshIfInstalled();
        Assert.Equal("v2", File.ReadAllText(installed));
    }

    [Fact]
    public void ALinkedSettingsFileStaysALinkAndItsTargetIsEdited()
    {
        if (OperatingSystem.IsWindows()) return;
        var target = Put("dotfiles.json", "{}");
        var link = Path.Combine(_temp, "config.json");
        File.CreateSymbolicLink(link, target);

        Json(link).Connect(Command);

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Contains("planstash", File.ReadAllText(target));
        Assert.Equal("{}", File.ReadAllText(Assert.Single(Backups(target))));
    }

    [Fact]
    public void CodexRefusesArgsSpreadOverLines()
    {
        const string content = "[mcp_servers.planstash]\ncommand = \"/old\"\nargs = [\n  \"mcp\",\n]\n";
        var path = Put("config.toml", content);

        Assert.Throws<IOException>(() => Codex(path).Connect(Command));

        Assert.Equal(content, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{ \"mcpServers\": [] }")]
    public void JsonOfAnUnexpectedShapeIsNotRewritten(string content)
    {
        var path = Put("config.json", content);

        Assert.Equal(AgentConnectionState.Unreadable, Json(path).State(Command));
        Assert.Throws<IOException>(() => Json(path).Connect(Command));
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void TheSettingsNameEveryMcpTool()
    {
        var tools = typeof(PlanTools).Assembly.GetTypes().SelectMany(t => t.GetMethods())
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>();

        var named = new AgentConfigProvider(new McpBinaryInstaller("", "")).Tools().Split(" · ");

        Assert.Equal(tools.Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
    }
}
