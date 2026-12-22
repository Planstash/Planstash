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
    public async Task ASplitByHeadingMakesOnePlanPerSection()
    {
        using (var catalog = new TestCatalog(Database))
            catalog.Plans.SavePlan("Payments", "# Payments\n\n## Rules\n\nr\n\n## API\n\na");

        Assert.Equal(0, await Run("split", "PL-1", "--by-heading", "2", "--group", "Payment flow"));
        Assert.Equal(2, await Run("split", "PL-1", "--by-heading", "seven"));
        Assert.Equal(2, await Run("split", "PL-1", "--by-heading", "2", "--bogus"));
        Assert.Equal(1, await Run("split", "PL-1", "--by-heading", "3"));

        using var check = new TestCatalog(Database);
        var children = check.Plans.AllPlans().Where(p => p.Id != "PL-1").ToList();
        Assert.Equal(["API", "Rules"], children.Select(c => c.Title).Order());
        Assert.All(children, c => Assert.Equal("Payment flow", c.Group));
    }

    [Fact]
    public async Task TheArchiveAgeIsKeptInTheCatalog()
    {
        Assert.Equal(0, await Run("archive-after", "7"));
        using (var catalog = new TestCatalog(Database)) Assert.Equal(7, catalog.Plans.ArchiveAfterDays());

        Assert.Equal(2, await Run("archive-after", "soon"));
        Assert.Equal(1, await Run("archive-after", "99999"));
    }

    [Fact]
    public async Task DecisionsListsAndRejectsAnUnknownState()
    {
        var tracked = Path.Combine(_temp, "tracked");
        Directory.CreateDirectory(Path.Combine(tracked, "api", ".git"));
        Assert.Equal(0, await Run("scan", tracked));

        Assert.Equal(0, await Run("decisions"));
        Assert.Equal(0, await Run("decisions", "--state", "all", "--repo", Path.Combine(tracked, "api")));
        Assert.Equal(2, await Run("decisions", "--state", "bogus"));
    }

    [Fact]
    public async Task TheStandupTakesASpanOrADateAndRefusesTheRest()
    {
        using (var catalog = new TestCatalog(Database)) catalog.Plans.SavePlan("Shipped today", "x");

        Assert.Equal(0, await Run("standup"));
        Assert.Equal(0, await Run("standup", "--since", "2026-12-14", "--json"));
        Assert.Equal(1, await Run("standup", "--since", "yesterday"));
        Assert.Equal(2, await Run("standup", "--bogus"));
    }

    [Fact]
    public async Task AnUnknownOptionIsRefused()
    {
        using (var catalog = new TestCatalog(Database))
        {
            catalog.Plans.SavePlan("Login", "x");
            catalog.Questions.Ask("PL-1", "Which?");
        }

        var results = await Task.WhenAll(
            Run("list", "--repo", "app"),
            Run("list", "--status"),
            Run("next", "--repo", "app"),
            Run("decisions", "--bogus"),
            Run("stale", "--json"),
            Run("conflicts", "--json"),
            Run("set-status", "PL-1", "closed", "--reason", "done"),
            Run("answer", "PL-1", "This one", "--id", "1"));

        Assert.All(results, code => Assert.Equal(2, code));
        using (var catalog = new TestCatalog(Database)) Assert.True(Assert.Single(catalog.Plans.AllPlans()).Waiting);
        Assert.Equal(0, await Run("list", "--status", "open", "--tag", "a", "--tag", "b", "--waiting"));
        Assert.Equal(0, await Run("set-status", "PL-1", "closed", "--note", "--done"));
    }
}
