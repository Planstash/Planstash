using Planstash.Core.Abstractions;
using Planstash.Core.Agents;
using Planstash.Core.Configuration;
using Planstash.Core.Diagnostics;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class DoctorTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-doctor-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private sealed class NoQuarantine : IProcessRunner
    {
        public ProcessResult Capture(string program, IReadOnlyList<string> arguments, string workingDirectory, TimeSpan timeout) =>
            throw new NotSupportedException();

        public string Run(string program, params string[] arguments) => throw new IOException("no attribute");
    }

    private static IReadOnlyList<DoctorCheck> Examine(string database, IMcpBinaryInstaller installer, Func<string, string> versionOf) =>
        new Doctor(database, installer, [], new NoQuarantine(), versionOf).Run();

    private McpBinaryInstaller Installer(string shipped) => new(shipped, Path.Combine(_temp, "bin", "planstash"));

    private static CheckLevel Level(IReadOnlyList<DoctorCheck> checks, string name) => checks.Single(c => c.Name == name).Level;

    [Fact]
    public void AMissingInstallationOnlyWarns()
    {
        var checks = Examine(Path.Combine(_temp, "none.db"), Installer(""), _ => "");

        Assert.Equal(CheckLevel.Warn, Level(checks, "catalog"));
        Assert.Equal(CheckLevel.Warn, Level(checks, "mcp binary"));
        Assert.DoesNotContain(checks, c => c.Level == CheckLevel.Fail);
    }

    [Fact]
    public void AHealthyInstallationIsOkAndABrokenOneFails()
    {
        var database = Path.Combine(_temp, "planstash.db");
        var root = Path.Combine(_temp, "code");
        Directory.CreateDirectory(root);
        using (var catalog = new TestCatalog(database)) catalog.Scans.Scan(root);
        var shipped = Path.Combine(_temp, "shipped");
        File.WriteAllText(shipped, "binary");
        var installer = Installer(shipped);
        installer.Install();

        var healthy = Examine(database, installer, _ => PlanstashVersion.Line);
        Assert.Equal(CheckLevel.Ok, Level(healthy, "catalog"));
        Assert.Equal(CheckLevel.Ok, Level(healthy, "mcp binary"));
        Assert.Equal(CheckLevel.Ok, Level(healthy, "folder"));

        Assert.Equal(CheckLevel.Warn, Level(Examine(database, installer, _ => "planstash 0.0.1 (schema 1)"), "mcp binary"));
        Assert.Equal(CheckLevel.Fail, Level(Examine(database, installer, _ => throw new IOException("crash")), "mcp binary"));
        File.WriteAllText(database, "not a database");
        File.Delete(database + "-wal");
        File.Delete(database + "-shm");
        Directory.Delete(root);
        Assert.Equal(CheckLevel.Fail, Level(Examine(database, installer, _ => PlanstashVersion.Line), "catalog"));
    }

    [Fact]
    public void TheInstalledBinaryIsReplacedWhenItsContentDiffersWhateverItsDate()
    {
        var shipped = Path.Combine(_temp, "shipped");
        File.WriteAllText(shipped, "new");
        File.SetLastWriteTimeUtc(shipped, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var installed = Path.Combine(_temp, "bin", "planstash");
        Directory.CreateDirectory(Path.GetDirectoryName(installed)!);
        File.WriteAllText(installed, "old");
        File.WriteAllText(installed + ".old-1", "leftover");

        new McpBinaryInstaller(shipped, installed).RefreshIfInstalled();

        Assert.Equal("new", File.ReadAllText(installed));
        Assert.False(File.Exists(installed + ".old-1"));
    }
}
