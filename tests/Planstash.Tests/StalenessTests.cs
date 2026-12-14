using System.Diagnostics;
using System.Globalization;
using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class StalenessTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-stale-").FullName;
    private readonly string _repo;
    private readonly TestCatalog _catalog;
    private readonly long _repoId;

    public StalenessTests()
    {
        _repo = Path.Combine(_temp, "app");
        Directory.CreateDirectory(Path.Combine(_repo, "src"));
        Directory.CreateDirectory(Path.Combine(_repo, "docs"));
        Git(_repo, "init", "-q", "-b", "main");
        foreach (var file in new[] { "PLAN.md", "src/Cart.cs", "src/Checkout.cs", "src/Old.cs", "docs/readme.md" })
            File.WriteAllText(Path.Combine(_repo, file), "old");
        Git(_repo, "add", "-A");
        Git(_repo, DateTimeOffset.UtcNow.AddDays(-10), "-c", "user.name=t", "-c", "user.email=t@example.com",
            "-c", "commit.gpgsign=false", "commit", "-q", "-m", "init");
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(_temp);
        _repoId = Assert.Single(_catalog.Repositories.ListRepositories()).Id;
    }

    public void Dispose()
    {
        _catalog.Dispose();
        // Git writes its objects read-only, which Windows refuses to delete.
        foreach (var file in Directory.EnumerateFiles(_temp, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_temp, recursive: true);
    }

    [Fact]
    public void CountsMissingAndChangedPathsSinceThePlanWasLastEdited()
    {
        var id = Plan("""
            # Checkout
            Touch `src/Cart.cs`, `src/Checkout.cs` and `src/Gone.cs`.
            See [the old code](src/Old.cs) and [docs](docs/readme.md).
            """);
        Edit(id, "src/Cart.cs");
        Edit(id, "src/Checkout.cs");

        var staleness = Staleness(id);

        Assert.NotNull(staleness);
        Assert.Equal(5, staleness.Referenced);
        Assert.Equal(1, staleness.Missing);
        Assert.Equal(2, staleness.Changed);
        Assert.Equal(["src/Gone.cs"], staleness.MissingPaths);
        Assert.Equal(["src/Cart.cs", "src/Checkout.cs"], staleness.ChangedPaths.Order());
        Assert.False(staleness.MayBeOutdated);
    }

    [Fact]
    public void TwoMissingPathsMakeAPlanPossiblyOutdated()
    {
        var id = Plan("Edit `src/Gone.cs` and `src/Vanished.cs`, then `src/Cart.cs`.");

        var staleness = Staleness(id);

        Assert.NotNull(staleness);
        Assert.Equal(2, staleness.Missing);
        Assert.True(staleness.MayBeOutdated);
        Assert.Contains(id, _catalog.Plans.ListPlans(stale: true).Plans.Select(p => p.Id));
        Assert.Contains(id, _catalog.Plans.ListPlans().Plans.Select(p => p.Id));
    }

    [Fact]
    public void FourChangedPathsMakeAPlanPossiblyOutdatedWithoutAnyMissing()
    {
        var id = Plan("Files: `src/Cart.cs`, `src/Checkout.cs`, `src/Old.cs` and `docs/readme.md`.");
        Edit(id, "src/Cart.cs");
        Edit(id, "src/Checkout.cs");
        Edit(id, "src/Old.cs");
        Assert.False(Staleness(id)!.MayBeOutdated);

        Edit(id, "docs/readme.md");

        var staleness = Staleness(id)!;
        Assert.Equal(0, staleness.Missing);
        Assert.Equal(4, staleness.Changed);
        Assert.True(staleness.MayBeOutdated);
        Assert.Contains(id, _catalog.Plans.ListPlans(stale: true).Plans.Select(p => p.Id));
    }

    [Fact]
    public void FinishedPlansAreNotJudged()
    {
        var id = Plan("`src/Gone.cs` and `src/Gone2.cs`");
        Assert.True(Staleness(id)!.MayBeOutdated);

        _catalog.Plans.SetStatus(id, PlanStatus.Closed, _catalog.Plans.GetPlan(id).Plan.Revision);

        Assert.Null(Staleness(id));
        Assert.DoesNotContain(id, _catalog.Plans.ListPlans(stale: true).Plans.Select(p => p.Id));
    }

    [Fact]
    public void WordsLinksAndPathsOutsideTheRepositoryAreNotChecked()
    {
        var id = Plan("""
            Run `and/or`, `Planstash.Core`, `../outside/secret.md` and `/etc/hosts.md`.
            See [the site](https://example.com/docs/guide.md) and `v1.2/3`.
            """);

        Assert.Null(Staleness(id));
    }

    [Fact]
    public void AFileAndAFolderCountAsReferencedPaths()
    {
        var id = Plan("Look in `docs/` and at `src/Cart.cs:12`.");

        var staleness = Staleness(id);

        Assert.NotNull(staleness);
        Assert.Equal(2, staleness.Referenced);
        Assert.Equal(0, staleness.Missing);
    }

    [Fact]
    public void TheDesktopListShowsTheBadgeAndTheDetailCounts()
    {
        var id = Plan("`src/Gone.cs` and `src/Vanished.cs`");
        var model = new MainViewModel(_catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans,
            _catalog.Claims, _catalog.Relations, _catalog.Commits, _catalog.Questions, null, _catalog.Staleness);

        model.Selected = model.Rows.Single(r => r.Id == id);

        Assert.Equal("May be outdated", model.Rows.Single(r => r.Id == id).Outdated);
        Assert.Contains("2 of 2 referenced files are missing", model.OutdatedText);
        Assert.Contains("src/Gone.cs", model.OutdatedText);
    }

    private string Plan(string markdown) => _catalog.Plans.SavePlan("Checkout", markdown, _repoId).Id;

    private PlanStaleness? Staleness(string id) =>
        _catalog.Staleness.ForPlans([_catalog.Plans.GetPlan(id).Plan]).GetValueOrDefault(id);

    // Commits a change to the file dated just after the plan's text was last saved, so the change counts.
    private void Edit(string id, string file)
    {
        var edited = DateTimeOffset.Parse(_catalog.Plans.GetPlan(id).Plan.UpdatedAt, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal);
        File.WriteAllText(Path.Combine(_repo, file), Guid.NewGuid().ToString());
        Git(_repo, "add", "-A");
        Git(_repo, edited.AddSeconds(5), "-c", "user.name=t", "-c", "user.email=t@example.com",
            "-c", "commit.gpgsign=false", "commit", "-q", "-m", $"edit {file}");
    }

    private static void Git(string directory, params string[] args) => Git(directory, null, args);

    private static void Git(string directory, DateTimeOffset? date, params string[] args)
    {
        var start = new ProcessStartInfo("git", args) { WorkingDirectory = directory, RedirectStandardOutput = true };
        if (date is { } at) start.Environment["GIT_COMMITTER_DATE"] = at.ToString("O", CultureInfo.InvariantCulture);
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
