using Planstash.Core.Abstractions;
using Planstash.Core.Agents;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class CommandLineLinkTests : IDisposable
{
    private sealed class Recorder : IProcessRunner
    {
        public List<string[]> Runs { get; } = [];

        public ProcessResult Capture(string program, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout) =>
            throw new NotSupportedException();

        public string Run(string program, params string[] arguments)
        {
            Runs.Add(arguments);
            return "";
        }
    }

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-path-").FullName;
    private readonly Recorder _processes = new();

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private CommandLineLink Link(string path)
    {
        var shipped = Path.Combine(_temp, "shipped");
        File.WriteAllText(shipped, "binary");
        return new(new McpBinaryInstaller(shipped, Path.Combine(_temp, "bin dir", "planstash")), _processes, path);
    }

    [Fact]
    public void PathsReachTheScriptAsArguments()
    {
        var path = Path.Combine(_temp, "usr", "planstash");

        Link(path).Add();

        var arguments = Assert.Single(_processes.Runs);
        Assert.Equal([Path.GetDirectoryName(path)!, Path.Combine(_temp, "bin dir", "planstash"), path], arguments[^3..]);
        Assert.DoesNotContain(arguments[..^3], a => a.Contains(_temp, StringComparison.Ordinal));
    }

    [Fact]
    public void AnotherProgramOfThatNameIsLeftAlone()
    {
        var path = Path.Combine(_temp, "planstash");
        File.WriteAllText(path, "someone else's");

        Assert.Throws<IOException>(() => Link(path).Add());
        Link(path).Remove();

        Assert.Empty(_processes.Runs);
    }
}
