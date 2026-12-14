using System.Diagnostics;

namespace Planstash.Tests;

public sealed class CliTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-cli-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    private string Database => Path.Combine(_temp, "planstash.db");

    private async Task<int> Run(params string[] args)
    {
        var start = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "planstash.dll"), .. args])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["PLANSTASH_DB"] = Database },
        };
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        await Task.WhenAll(output, error);
        return process.ExitCode;
    }

    [Fact]
    public async Task AScriptMustConfirmARestore()
    {
        string backup;
        using (var catalog = new TestCatalog(Database))
        {
            backup = catalog.Backups.Create().Name;
            catalog.Plans.SavePlan("Kept unless confirmed", "x");
        }

        Assert.Equal(1, await Run("backup", "restore", backup));
        using (var catalog = new TestCatalog(Database)) Assert.Single(catalog.Plans.AllPlans());

        Assert.Equal(0, await Run("backup", "restore", backup, "--yes"));
        using (var catalog = new TestCatalog(Database)) Assert.Empty(catalog.Plans.AllPlans());
        Assert.Equal(2, await Run("backup", "bogus"));
    }

    [Fact]
    public async Task TheAgentScorecardTakesOnlyItsOwnOptions()
    {
        Assert.Equal(2, await Run("agents"));
        Assert.Equal(2, await Run("agents", "--stats", "--days", "0"));
        Assert.Equal(2, await Run("agents", "--stats", "--days", "soon"));
        Assert.Equal(2, await Run("agents", "--stats", "--bogus"));
        Assert.Equal(0, await Run("agents", "--stats", "--days", "30", "--json"));
    }

    [Fact]
    public async Task TheArchiveAgeIsKeptInTheCatalog()
    {
        Assert.Equal(0, await Run("archive-after", "7"));
        using (var catalog = new TestCatalog(Database)) Assert.Equal(7, catalog.Plans.ArchiveAfterDays());

        Assert.Equal(2, await Run("archive-after", "soon"));
        Assert.Equal(1, await Run("archive-after", "99999"));
    }
}
