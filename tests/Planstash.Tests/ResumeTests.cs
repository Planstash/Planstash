using System.Diagnostics;
using System.Globalization;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class ResumeTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-resume-").FullName;
    private readonly string _repo;
    private readonly TestCatalog _catalog;
    private readonly long _repoId;
    private readonly string _id;

    public ResumeTests()
    {
        _repo = Path.Combine(_temp, "src", "app");
        Directory.CreateDirectory(_repo);
        Git(_repo, "init", "-q", "-b", "main");
        Save(_repo, "PLAN.md", "# Plan", "base", DateTimeOffset.UtcNow.AddDays(-10));
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(Path.Combine(_temp, "src"));
        _repoId = Assert.Single(_catalog.Repositories.ListRepositories()).Id;
        _id = _catalog.Plans.SavePlan("Login page", "# Login", _repoId).Id;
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

    private static void Save(string directory, string file, string text, string subject, DateTimeOffset at)
    {
        File.WriteAllText(Path.Combine(directory, file), text);
        Git(directory, "add", file);
        Commit(directory, subject, at);
    }

    private static void Commit(string directory, string subject, DateTimeOffset at) => Git(directory, at,
        "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false",
        "commit", "-q", "-m", subject);

    private string Worktree(string branch)
    {
        var path = Path.Combine(_temp, branch.Replace('/', '-'));
        Git(_repo, "worktree", "add", "-q", "-b", branch, path);
        Save(path, "form.cs", "class Form {}", "Add the form", DateTimeOffset.UtcNow.AddDays(-10));
        return Git(path, "rev-parse", "--show-toplevel");
    }

    private ResumePack Build(PlanChanges? changes = null) =>
        _catalog.Resume.Build(_catalog.Plans.GetPlan(_id), changes);

    [Fact]
    public void ThePackHoldsTheWorkTheCommitsAndTheChangedFilesOfTheClaim()
    {
        var worktree = Worktree("feature/login");
        var token = _catalog.Claims.Claim(_id, new("codex login", Branch: "feature/login", Worktree: worktree), "mcp:codex").ClaimToken;
        _catalog.Claims.AddNote(_id, "Wrote the form, tests still red.", NoteKind.Progress, token, "feature/login", null, "mcp:codex");
        _catalog.Claims.AddNote(_id, "Use the existing validator for the form.", NoteKind.Decision, token, null, null, "mcp:codex");
        _catalog.Claims.AddNote(_id, "Tests are green.", NoteKind.Progress, token, null, null, "mcp:codex");
        Save(worktree, "login.cs", "class Login {}", "Add the login form", DateTimeOffset.UtcNow);
        File.WriteAllText(Path.Combine(worktree, "form.cs"), "class Form { }");
        File.WriteAllText(Path.Combine(worktree, "scratch.txt"), "x");

        var pack = Build();

        Assert.Equal(["Tests are green.", "Use the existing validator for the form.", "Wrote the form, tests still red."],
            pack.Work.Select(n => n.Body));
        Assert.All(pack.Work, n => Assert.NotEqual(NoteKind.Handoff, n.Kind));
        Assert.NotNull(pack.Git);
        // The commit made before the claim is not part of this claim's work.
        Assert.Equal(["Add the login form"], pack.Git.Commits.Select(c => c.Subject));
        Assert.Contains(pack.Git.Files, f => f.Status == "M" && f.Path == "form.cs");
        Assert.Contains(pack.Git.Files, f => f.Status == "??" && f.Path == "scratch.txt");
        Assert.False(pack.Truncated);
    }

    [Fact]
    public void AReleasedPlanNamesItsBranchAndWhatWasCommittedOnIt()
    {
        var worktree = Worktree("feature/login");
        var token = _catalog.Claims.Claim(_id, new("codex login", Branch: "feature/login", Worktree: worktree), "mcp:codex").ClaimToken;
        Save(worktree, "login.cs", "class Login {}", "Add the login form", DateTimeOffset.UtcNow);
        _catalog.Claims.Release(_id, token,
            "Finished the form fields. Stopped before the validation tests. Next: write the tests for empty input.", null, "mcp:codex");

        var detail = _catalog.Plans.GetPlan(_id);
        var pack = Build();

        Assert.Null(detail.Plan.Claim);
        Assert.Equal("feature/login", detail.LastHandoff!.Branch);
        Assert.Equal("mcp:codex", detail.LastHandoff.Actor);
        Assert.NotNull(pack.Git);
        Assert.Contains("Add the login form", pack.Git.Commits.Select(c => c.Subject));
        // No worktree is known once the claim is released, so no file is listed.
        Assert.Empty(pack.Git.Files);
    }

    [Fact]
    public void DependenciesThatLeftAHandoffAreIncluded()
    {
        var api = _catalog.Plans.SavePlan("API contract", "# API", _repoId).Id;
        var token = _catalog.Claims.Claim(api, new("api", Branch: "api"), "mcp:codex").ClaimToken;
        _catalog.Claims.Release(api, token, "Endpoints are defined. Stopped at the auth tests. Next: add the token refresh.", null, "mcp:codex");
        _catalog.Relations.AddDependency(_id, api);

        var pack = Build();

        var dependency = Assert.Single(pack.Dependencies);
        Assert.Equal(api, dependency.Id);
        Assert.Contains("Endpoints are defined", dependency.LastHandoff!.Body);
    }

    [Fact]
    public void CapsKeepThePackShortAndSayWhenTheyCutSomething()
    {
        var worktree = Worktree("feature/login");
        var token = _catalog.Claims.Claim(_id, new("codex login", Branch: "feature/login", Worktree: worktree), "mcp:codex").ClaimToken;
        for (var i = 0; i < 12; i++)
            Save(worktree, $"part{i}.cs", $"class Part{i} {{}}", $"Part {i}", DateTimeOffset.UtcNow);
        for (var i = 0; i < 55; i++) File.WriteAllText(Path.Combine(worktree, $"new{i:00}.txt"), "x");
        var padding = new string('a', 2000);
        for (var i = 0; i < 6; i++)
            _catalog.Claims.AddNote(_id, padding, NoteKind.Progress, token, null, null, "mcp:codex");

        var pack = Build();

        Assert.Equal(5, pack.Work.Count);
        Assert.All(pack.Work, n => Assert.Equal(601, n.Body.Length));
        Assert.NotNull(pack.Git);
        Assert.Equal(10, pack.Git.Commits.Count);
        Assert.True(pack.Git.CommitsTruncated);
        Assert.Equal(50, pack.Git.Files.Count);
        Assert.True(pack.Git.FilesTruncated);
        Assert.True(pack.Truncated);
    }

    [Fact]
    public void TheChangedTextIsCapped()
    {
        var lines = Enumerable.Range(0, 100).Select(i => new DiffLine(DiffKind.Added, $"line {i}")).ToList();

        var pack = Build(new PlanChanges(ChangeBase.AgentRead, "2026-12-15T10:00:00.0000000Z", lines));

        Assert.Equal(60, pack.Changes!.Lines.Count);
        Assert.True(pack.Truncated);
    }

    [Fact]
    public void AWorktreeThatGitDoesNotListIsNotRead()
    {
        var outside = Path.Combine(_temp, "outside");
        Directory.CreateDirectory(outside);
        Git(outside, "init", "-q");
        Save(outside, "x.txt", "x", "Elsewhere", DateTimeOffset.UtcNow);
        _catalog.Claims.Claim(_id, new("codex", Branch: "no-such-branch", Worktree: outside), "mcp:codex");

        var pack = Build();

        Assert.Null(pack.Git);
        Assert.Empty(pack.Work);
    }

    [Fact]
    public void ChangesAreCountedFromWhatThisAgentLastRead()
    {
        var plan = _catalog.Plans.SavePlan("Notes", "# Plan\n\none\ntwo\n", _repoId);
        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        _catalog.Plans.UpdatePlan(plan.Id, "# Plan\n\none\nthree\n", plan.Revision);

        var seen = _catalog.Plans.ChangesSinceRead(plan.Id, "mcp:codex");
        var never = _catalog.Plans.ChangesSinceRead(plan.Id, "mcp:claude");

        Assert.Equal(ChangeBase.AgentRead, seen!.Since);
        Assert.Equal(["-two", "+three"], Changed(seen));
        Assert.Equal(ChangeBase.PreviousVersion, never!.Since);
        Assert.Equal(["-two", "+three"], Changed(never));
        Assert.Equal(["-two", "+three"], Changed(_catalog.Plans.ChangesSinceRead(plan.Id)));

        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        Assert.Null(_catalog.Plans.ChangesSinceRead(plan.Id, "mcp:codex"));
    }

    [Fact]
    public void TheChangesAreMeasuredBeforeTheReadIsRecorded()
    {
        var plan = _catalog.Plans.SavePlan("Notes", "# Plan\n\none\n", _repoId);
        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        _catalog.Plans.UpdatePlan(plan.Id, "# Plan\n\none\nthree\n", plan.Revision);

        var changes = _catalog.Plans.ChangesSinceRead(plan.Id, "mcp:codex");
        _catalog.Accesses.RecordAccess(plan.Id, "mcp:codex");
        var pack = _catalog.Resume.Build(_catalog.Plans.GetPlan(plan.Id), changes);

        Assert.Equal(["+three"], Changed(pack.Changes));
    }

    private static string[] Changed(PlanChanges? changes) =>
        changes!.Lines.Where(l => l.Kind is DiffKind.Added or DiffKind.Removed)
            .Select(l => (l.Kind == DiffKind.Added ? "+" : "-") + l.Text)
            .ToArray();
}
