using System.Diagnostics;
using System.Globalization;
using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class CommitTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-commit-").FullName;
    private readonly string _repo;
    private readonly TestCatalog _catalog;
    private readonly long _repoId;
    private readonly string _id;

    public CommitTests()
    {
        _repo = Path.Combine(_temp, "src", "app");
        Directory.CreateDirectory(_repo);
        Git(_repo, "init", "-q", "-b", "main");
        File.WriteAllText(Path.Combine(_repo, "PLAN.md"), "# Plan");
        Commit(_repo, DateTimeOffset.UtcNow.AddDays(-10));
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(Path.Combine(_temp, "src"));
        _repoId = Assert.Single(_catalog.Repositories.ListRepositories()).Id;
        _id = _catalog.Plans.SavePlan("Login page", "# body", _repoId).Id;
    }

    public void Dispose()
    {
        _catalog.Dispose();
        // Git writes its objects read-only, which Windows refuses to delete.
        foreach (var file in Directory.EnumerateFiles(_temp, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_temp, recursive: true);
    }

    private static string Git(string directory, params string[] args) => Git(directory, null, args);

    private static string Git(string directory, DateTimeOffset? date, params string[] args)
    {
        var start = new ProcessStartInfo("git", args) { WorkingDirectory = directory, RedirectStandardOutput = true };
        if (date is { } at) start.Environment["GIT_COMMITTER_DATE"] = at.ToString("O", CultureInfo.InvariantCulture);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return output.Trim();
    }

    private static void Commit(string directory, DateTimeOffset at) => Git(directory, at,
        "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false",
        "commit", "-q", "--allow-empty", "-m", "work");

    private string Worktree(string branch, DateTimeOffset committed)
    {
        var path = Path.Combine(_temp, branch.Replace('/', '-'));
        Git(_repo, "worktree", "add", "-q", "-b", branch, path);
        Commit(path, committed);
        return Git(path, "rev-parse", "--show-toplevel");
    }

    private ClaimCommit? Claim(string? branch = null, string? worktree = null)
    {
        _catalog.Claims.Claim(_id, new("session", Branch: branch, Worktree: worktree, Takeover: true), "mcp:codex");
        return _catalog.Commits.LastCommit(_catalog.Plans.GetPlan(_id).Plan);
    }

    private static void Near(DateTimeOffset expected, ClaimCommit? commit) =>
        Assert.InRange((commit!.CommittedAt - expected).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(2));

    [Fact]
    public void TheBranchComesBeforeTheWorktree()
    {
        var hour = DateTimeOffset.UtcNow.AddHours(-1);
        var week = DateTimeOffset.UtcNow.AddDays(-7);
        var login = Worktree("feature/login", hour);
        var other = Worktree("other", week);

        Near(hour, Claim("feature/login", other));
        Near(hour, Claim("refs/heads/feature/login"));
        Near(week, Claim(worktree: other));
        Near(week, Claim("no-such-branch", other + Path.DirectorySeparatorChar));
        Near(hour, Claim(worktree: login));
    }

    [Fact]
    public void WhatAnAgentReportsIsOnlyComparedWithWhatGitLists()
    {
        var outside = Path.Combine(_temp, "outside");
        Directory.CreateDirectory(outside);
        Git(outside, "init", "-q");
        Commit(outside, DateTimeOffset.UtcNow);

        Assert.Null(Claim("*", outside));
        Assert.Null(Claim("feature", "relative/path"));
        Assert.Null(Claim("--output=" + Path.Combine(_temp, "written"), "--help"));
        Assert.Null(Claim("main~1", "/bad\0path"));
        Assert.False(File.Exists(Path.Combine(_temp, "written")));
    }

    [Fact]
    public void NothingIsReadWithoutAClaimOrARepository()
    {
        Assert.Null(_catalog.Commits.LastCommit(_catalog.Plans.GetPlan(_id).Plan));
        var loose = _catalog.Plans.SavePlan("Loose", "x").Id;
        _catalog.Claims.Claim(loose, new("session", Branch: "main"), "mcp:codex");

        Assert.Null(_catalog.Commits.LastCommit(_catalog.Plans.GetPlan(loose).Plan));
    }

    [Fact]
    public void AClaimIsQuietAfterTwoDaysWithoutACommit()
    {
        _catalog.Claims.Claim(_id, new("session", Branch: "main"), "mcp:codex");
        var plan = _catalog.Plans.GetPlan(_id).Plan;
        // The commit is ten days old, but the claim has only just been made.
        Assert.False(_catalog.Commits.LastCommit(plan)!.IsQuiet);

        var held = plan with { Claim = plan.Claim! with { ClaimedAt = DateTime.UtcNow.AddDays(-3).ToString("O") } };
        Assert.True(_catalog.Commits.LastCommit(held)!.IsQuiet);

        Commit(_repo, DateTimeOffset.UtcNow.AddDays(-1));
        Assert.False(_catalog.Commits.LastCommit(held)!.IsQuiet);
    }

    [Fact]
    public async Task TheClaimBannerShowsTheLastCommit()
    {
        _catalog.Claims.Claim(_id, new("session", Branch: "main"), "mcp:codex");
        var model = new MainViewModel(_catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans,
            _catalog.Claims, _catalog.Relations, _catalog.Commits, _catalog.Questions);

        model.Selected = model.Rows.Single(r => r.Id == _id);
        await model.CommitLookup;

        Assert.StartsWith("Last commit: ", model.CommitText);
        Assert.False(model.IsQuiet);

        model.ReleaseClaimCommand.Execute(null);
        await model.CommitLookup;
        Assert.Null(model.CommitText);
    }
}
