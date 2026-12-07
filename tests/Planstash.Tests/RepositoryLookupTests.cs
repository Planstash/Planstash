using Planstash.Core.Exceptions;

namespace Planstash.Tests;

public sealed class RepositoryLookupTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-lookup-").FullName;
    private readonly TestCatalog _catalog;
    private readonly string _root;

    public RepositoryLookupTests()
    {
        _root = Path.Combine(_temp, "code");
        Directory.CreateDirectory(Path.Combine(_root, "app", ".git"));
        Directory.CreateDirectory(Path.Combine(_root, "app-two", ".git"));
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(_root);
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    [Fact]
    public void FindsTheRepositoryFromAnyFolderInsideIt()
    {
        Assert.Equal("app", _catalog.Repositories.FindRepository(Path.Combine(_root, "app", "src", "deep")).Name);
        Assert.Equal("app-two", _catalog.Repositories.FindRepository(Path.Combine(_root, "app-two")).Name);
    }

    [Fact]
    public void AWorktreeElsewhereBelongsToItsMainCheckout()
    {
        var worktree = Path.Combine(_temp, "elsewhere");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {Path.Combine(_root, "app", ".git", "worktrees", "x")}\n");

        Assert.Equal("app", _catalog.Repositories.FindRepository(worktree).Name);
    }

    [Theory]
    [InlineData("relative/folder", "invalid_input")]
    [InlineData("/nowhere/at/all", "not_found")]
    public void RefusesFoldersItDoesNotTrack(string path, string code) =>
        Assert.Equal(code, Assert.Throws<PlanstashException>(() => _catalog.Repositories.FindRepository(path)).Code);
}
