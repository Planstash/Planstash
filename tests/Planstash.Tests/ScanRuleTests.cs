using Planstash.Core.Exceptions;
using Planstash.Core.Models;
using Planstash.Core.Scanning;

namespace Planstash.Tests;

public sealed class ScanRuleTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-rules-").FullName;
    private readonly string _root;
    private readonly string _repo;
    private readonly TestCatalog _catalog;

    public ScanRuleTests()
    {
        _root = Path.Combine(_temp, "code");
        _repo = Path.Combine(_root, "app");
        Directory.CreateDirectory(Path.Combine(_repo, ".git"));
        Directory.CreateDirectory(Path.Combine(_repo, "design"));
        File.WriteAllText(Path.Combine(_repo, "PLAN.md"), "# Default plan");
        File.WriteAllText(Path.Combine(_repo, "design", "api.md"), "# API design");
        File.WriteAllText(Path.Combine(_repo, "README.md"), "# Readme");
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private IEnumerable<string> Titles() => _catalog.Plans.AllPlans().Select(p => p.Title).Order();

    [Theory]
    [InlineData("design/*.md", "design/api.md", true)]
    [InlineData("design/*.md", "design/deep/api.md", false)]
    [InlineData("design/**/*.md", "design/api.md", true)]
    [InlineData("design/", "design/deep/api.md", true)]
    [InlineData("**/TODO.md", "todo.md", true)]
    [InlineData("a?.md", "ab.md", true)]
    [InlineData("a.md", "abmd", false)]
    public void PatternsMatchRelativePaths(string pattern, string path, bool expected) =>
        Assert.Equal(expected, PathPattern.Matches(pattern, path));

    [Theory]
    [InlineData("PLAN.md", true)]
    [InlineData("release-plan.md", true)]
    [InlineData("design.md", false)]
    [InlineData("plans/a/b.md", true)]
    [InlineData("plans/README.md", false)]
    [InlineData("docs/gelistirme-planı.md", true)]
    [InlineData("docs/explanation.md", false)]
    [InlineData(".claude/plans/quiet-otter.md", true)]
    [InlineData(".cursor/plans/login.md", true)]
    [InlineData("packages/web/plans/login.md", true)]
    [InlineData("packages/web/docs/login-plan.md", true)]
    [InlineData("packages/web/docs/login.md", false)]
    [InlineData("specs/001-login/plan.md", true)]
    [InlineData("specs/001-login/spec.md", false)]
    [InlineData("src/login/PLAN.md", true)]
    [InlineData("src/login/login.plan.md", true)]
    [InlineData("src/content/pricing-plans.md", false)]
    [InlineData("src/planner/notes.md", false)]
    [InlineData("vendor/lib/plans/a.md", false)]
    [InlineData("tests/fixtures/plan.md", false)]
    [InlineData("docs/vendor/move-plan.md", true)]
    [InlineData("src/plans/a.txt", false)]
    public void TheDefaultLocationsAreFoundAtAnyDepth(string path, bool expected) =>
        Assert.Equal(expected, PathPattern.IsTracked(path, RepoRules.Default, "app"));

    [Fact]
    public void ATrackedFolderCanBeThePlanFolderItself()
    {
        var folder = Path.Combine(_temp, "home", ".claude", "plans");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "quiet-otter.md");
        File.WriteAllText(file, "# From Claude Code");
        Assert.True(Assert.Single(Assert.Single(_catalog.Scans.Preview(folder)).Files).IsDefault);

        _catalog.Scans.Scan(folder);
        Assert.Equal(["From Claude Code"], Titles());

        File.Delete(file);
        _catalog.Scans.Scan(folder);
        Assert.Equal(Availability.Missing, _catalog.Plans.AllPlans().Single().Availability);
        File.WriteAllText(file, "# From Claude Code");
        _catalog.Scans.Scan(folder);
        Assert.Equal(Availability.Ok, _catalog.Plans.AllPlans().Single().Availability);
        Assert.Equal([file], Directory.GetFileSystemEntries(folder));
    }

    [Fact]
    public void PreviewListsEveryMarkdownFileWithoutTrackingAnything()
    {
        var repository = Assert.Single(_catalog.Scans.Preview(_root));

        Assert.Equal(["PLAN.md", "README.md", "design/api.md"], repository.Files.Select(f => f.Path).Order(StringComparer.Ordinal));
        Assert.True(repository.Files.Single(f => f.Path == "PLAN.md").IsDefault);
        Assert.Empty(_catalog.Repositories.Roots());
    }

    [Fact]
    public void RulesAddAndLeaveOutFilesAndKeepHistory()
    {
        _catalog.Rules.Save(_repo, new(["design/*.md"], []));
        _catalog.Scans.Scan(_root);
        Assert.Equal(["API design", "Default plan"], Titles());
        var dropped = _catalog.Plans.AllPlans().Single(p => p.Title == "Default plan").Id;

        _catalog.Rules.Save(_repo, new(["design/*.md"], ["PLAN.md"]));
        _catalog.Scans.Scan(_root);
        Assert.Equal(["API design"], Titles());
        Assert.Equal("not_found", Assert.Throws<PlanstashException>(() => _catalog.Plans.GetPlan(dropped)).Code);

        _catalog.Rules.Save(_repo, new([], []));
        _catalog.Scans.Scan(_root);
        Assert.Equal(["Default plan"], Titles());
        Assert.Equal(dropped, Assert.Single(_catalog.Plans.AllPlans()).Id);
    }

    [Fact]
    public void ASkippedRepositoryIsNotTracked()
    {
        _catalog.Rules.Save(_repo, new([], [], Skip: true));

        _catalog.Scans.Scan(_root);

        Assert.Empty(Titles());
        Assert.Empty(_catalog.Repositories.ListRepositories());
    }

    [Fact]
    public void AWorktreeIsTrackedOnlyWhenChosen()
    {
        var worktree = Path.Combine(_root, "feature");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {Path.Combine(_repo, ".git", "worktrees", "feature")}\n");
        File.WriteAllText(Path.Combine(worktree, "PLAN.md"), "# In the worktree");
        _catalog.Scans.Scan(_root);
        Assert.DoesNotContain("In the worktree", Titles());
        Assert.Contains(_catalog.Scans.Preview(_root), r => r.IsLinked);

        _catalog.Rules.Save(worktree, new([], [], TrackLinked: true));
        _catalog.Scans.Scan(_root);

        Assert.Contains("In the worktree", Titles());
    }
}
