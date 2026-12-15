using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Planstash.Cli.Commands;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class ConflictTests : IDisposable
{
    private const string Codex = "mcp:codex";
    private const string Claude = "mcp:claude";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-conflict-").FullName;
    private readonly string _src;
    private readonly string _repo;
    private readonly TestCatalog _catalog;

    public ConflictTests()
    {
        _src = Path.Combine(_temp, "src");
        _repo = Path.Combine(_src, "app");
        Directory.CreateDirectory(_repo);
        Git(_repo, "init", "-q", "-b", "main");
        Commit(_repo, DateTimeOffset.UtcNow.AddDays(-10), "start");
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(_src);
    }

    public void Dispose()
    {
        _catalog.Dispose();
        // Git writes its objects read-only, which Windows refuses to delete.
        foreach (var file in Directory.EnumerateFiles(_temp, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_temp, recursive: true);
    }

    // Work done after a claim is dated in the future, so it is after the claim whatever the clock says.
    private static DateTimeOffset Later => DateTimeOffset.UtcNow.AddMinutes(1);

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

    // Stages everything, deletions included, and commits it at the given date.
    private static void Commit(string tree, DateTimeOffset at, string message = "work")
    {
        Git(tree, "add", "-A");
        Git(tree, at, "-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false",
            "commit", "-q", "--allow-empty", "-m", message);
    }

    private static void Write(string tree, string file)
    {
        var path = Path.Combine(tree, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
    }

    private void Scan() => _catalog.Scans.Scan(_src);

    // A worktree of a repository on a new branch, in a folder of its own that no scan covers.
    private string Worktree(string root, string branch)
    {
        var path = Path.Combine(_temp, Path.GetRandomFileName());
        Git(root, "worktree", "add", "-q", "-b", branch, path);
        return Git(path, "rev-parse", "--show-toplevel");
    }

    private string Plan(string title, long? repo = null) => _catalog.Plans.SavePlan(title, "# body", repo ?? RepoId).Id;

    private long RepoId => Assert.Single(_catalog.Repositories.ListRepositories(), r => r.Path == _repo).Id;

    private void Claim(string id, string actor, string? worktree) =>
        _catalog.Claims.Claim(id, new("session " + actor, Worktree: worktree, Takeover: true), actor);

    private Planstash.Core.Models.PlanSummary Summary(string id) => _catalog.Plans.GetPlan(id).Plan;

    [Fact]
    public void ClaimsThatChangeTheSameFilesWarnEachOther()
    {
        var login = Plan("Login page");
        var checkout = Plan("Checkout");
        var loginTree = Worktree(_repo, "feature/login");
        var checkoutTree = Worktree(_repo, "feature/checkout");
        Claim(login, Codex, loginTree);
        Claim(checkout, Claude, checkoutTree);

        Write(loginTree, "src/login.cs");
        Commit(loginTree, Later);
        Write(checkoutTree, "src/login.cs");
        Write(checkoutTree, "src/cart.cs");
        Scan();

        var conflict = Assert.Single(_catalog.Conflicts.ForPlan(login));
        Assert.Equal(checkout, conflict.PlanId);
        Assert.Equal(Claude, conflict.Owner);
        Assert.Equal<string>(["src/login.cs"], conflict.SharedFiles);
        Assert.Equal(1, conflict.SharedCount);
        Assert.Equal(login, Assert.Single(_catalog.Conflicts.ForPlan(checkout)).PlanId);

        var overlap = Assert.Single(_catalog.Conflicts.Overlaps());
        Assert.Equal((login, checkout), (overlap.FirstId, overlap.SecondId));
        Assert.Equal((Codex, Claude), (overlap.FirstOwner, overlap.SecondOwner));
        Assert.Equal<string>(["src/login.cs"], overlap.SharedFiles);
    }

    [Fact]
    public void AClaimCountsOnlyWhatItChangedSinceTheClaim()
    {
        var tree = Worktree(_repo, "feature/work");
        Write(tree, "src/old.cs");
        Commit(tree, DateTimeOffset.UtcNow.AddDays(-2));
        var plan = Plan("Work");
        Claim(plan, Codex, tree);

        // Committed before the claim, so it is not part of it.
        Assert.Empty(_catalog.Changes.ChangedSinceClaim(Summary(plan))!);

        Write(tree, "src/new.cs");
        Commit(tree, Later);
        // Added and removed again since the claim: the net change is nothing.
        Write(tree, "src/scratch.cs");
        Commit(tree, Later);
        File.Delete(Path.Combine(tree, "src", "scratch.cs"));
        Commit(tree, Later);
        Write(tree, "src/draft.cs");

        Assert.Equal<string>(["src/draft.cs", "src/new.cs"], _catalog.Changes.ChangedSinceClaim(Summary(plan))!);
    }

    [Fact]
    public void ALongListOfSharedFilesIsCapped()
    {
        var first = Worktree(_repo, "feature/first");
        var second = Worktree(_repo, "feature/second");
        var a = Plan("First");
        var b = Plan("Second");
        Claim(a, Codex, first);
        Claim(b, Claude, second);
        for (var i = 0; i < 12; i++)
        {
            Write(first, $"src/file{i:00}.cs");
            Write(second, $"src/file{i:00}.cs");
        }
        Commit(first, Later);

        var conflict = Assert.Single(_catalog.Conflicts.ForPlan(a));
        Assert.Equal(12, conflict.SharedCount);
        Assert.Equal(10, conflict.SharedFiles.Count);
    }

    [Fact]
    public void OtherRepositoriesDoNotConflictAndExpiredClaimsAreLeftOut()
    {
        var first = Worktree(_repo, "feature/one");
        var second = Worktree(_repo, "feature/two");
        var a = Plan("One");
        var b = Plan("Two");
        Claim(a, Codex, first);
        Claim(b, Claude, second);
        Write(first, "src/shared.cs");
        Write(second, "src/shared.cs");
        Scan();

        // A second repository with its own claim on the same relative path.
        var other = Path.Combine(_temp, "other", "app");
        Directory.CreateDirectory(other);
        Git(other, "init", "-q", "-b", "main");
        Commit(other, DateTimeOffset.UtcNow.AddDays(-10), "start");
        _catalog.Scans.Scan(Path.Combine(_temp, "other"));
        var otherRepo = _catalog.Repositories.ListRepositories().Single(r => r.Path == other).Id;
        var elsewhere = Plan("Elsewhere", otherRepo);
        var elsewhereTree = Worktree(other, "feature/elsewhere");
        Write(elsewhereTree, "src/shared.cs");
        Claim(elsewhere, Codex, elsewhereTree);

        Assert.Empty(_catalog.Conflicts.ForPlan(elsewhere));
        var overlap = Assert.Single(_catalog.Conflicts.Overlaps());
        Assert.Equal((a, b), (overlap.FirstId, overlap.SecondId));

        _catalog.ExpireClaims();
        Assert.Empty(_catalog.Conflicts.ForPlan(a));
        Assert.Empty(_catalog.Conflicts.Overlaps());
    }

    [Fact]
    public void ChangesAreCachedUntilTheNextScan()
    {
        var first = Worktree(_repo, "feature/cache-one");
        var second = Worktree(_repo, "feature/cache-two");
        var a = Plan("Cached one");
        var b = Plan("Cached two");
        Claim(a, Codex, first);
        Claim(b, Claude, second);
        Assert.Empty(_catalog.Conflicts.ForPlan(a));

        Write(first, "src/later.cs");
        Write(second, "src/later.cs");
        Assert.Empty(_catalog.Conflicts.ForPlan(a));

        Scan();
        Assert.Single(_catalog.Conflicts.ForPlan(a));
    }

    [Fact]
    public void AClaimWithoutAKnownWorktreeOrBranchHasNoFiles()
    {
        var loose = Plan("Loose");
        Claim(loose, Codex, Path.Combine(_temp, "nowhere"));
        Assert.Null(_catalog.Changes.ChangedSinceClaim(Summary(loose)));
        Assert.Empty(_catalog.Conflicts.ForPlan(loose));
    }

    [Fact]
    public void AClaimMadeOnlyWithABranchCountsItsCommits()
    {
        var tree = Worktree(_repo, "feature/branch-only");
        Write(tree, "src/branch.cs");
        Commit(tree, Later);
        var plan = Plan("Branch only");
        _catalog.Claims.Claim(plan, new("session", Branch: "feature/branch-only", Takeover: true), Codex);

        Assert.Equal<string>(["src/branch.cs"], _catalog.Changes.ChangedSinceClaim(Summary(plan))!);
    }

    [Fact]
    public async Task TheCommandListsTheOverlaps()
    {
        var first = Worktree(_repo, "feature/cli-one");
        var second = Worktree(_repo, "feature/cli-two");
        Claim(Plan("CLI one"), Codex, first);
        Claim(Plan("CLI two"), Claude, second);
        Write(first, "src/cli.cs");
        Write(second, "src/cli.cs");
        Scan();

        var output = new StringWriter();
        var original = Console.Out;
        Console.SetOut(output);
        try
        {
            Assert.Equal(0, await new ConflictsCommand(_catalog.Conflicts).RunAsync([]));
        }
        finally
        {
            Console.SetOut(original);
        }
        var text = output.ToString();
        Assert.Contains("PL-", text);
        Assert.Contains($"({Codex}) and ", text);
        Assert.Contains("  src/cli.cs", text);
    }

    [Fact]
    public async Task ClaimAndGetPlanTellTheAgentsAboutTheOverlap()
    {
        var first = Worktree(_repo, "feature/mcp-one");
        var second = Worktree(_repo, "feature/mcp-two");
        var a = Plan("MCP one");
        var b = Plan("MCP two");
        Claim(a, Codex, first);
        Write(first, "src/mcp.cs");
        Commit(first, Later);
        Write(second, "src/mcp.cs");
        _catalog.Dispose();

        await using var codex = await Connect("codex");
        await using var claude = await Connect("claude");
        var claimed = await Call(claude, "claim_plan", new { id = b, session_label = "claude", worktree = second });
        var conflict = Assert.Single(claimed.GetProperty("conflicts").EnumerateArray());
        Assert.Equal(a, conflict.GetProperty("plan_id").GetString());
        Assert.Equal(Codex, conflict.GetProperty("owner").GetString());
        Assert.Equal("src/mcp.cs", conflict.GetProperty("shared_files")[0].GetString());

        var seen = await Call(codex, "get_plan", new { id = a });
        Assert.Equal(b, Assert.Single(seen.GetProperty("conflicts").EnumerateArray()).GetProperty("plan_id").GetString());
    }

    [Fact]
    public async Task ThePlanDetailAndTheRepositoryOverviewWarnAboutTheOverlap()
    {
        var first = Worktree(_repo, "feature/view-one");
        var second = Worktree(_repo, "feature/view-two");
        var a = Plan("View one");
        var b = Plan("View two");
        Claim(a, Codex, first);
        Claim(b, Claude, second);
        Write(first, "src/view.cs");
        Commit(first, Later);
        Write(second, "src/view.cs");
        Scan();

        var detail = new MainViewModel(_catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans,
            _catalog.Claims, _catalog.Relations, _catalog.Commits, _catalog.Questions, conflicts: _catalog.Conflicts);
        detail.Selected = detail.Rows.Single(r => r.Id == b);
        await detail.ConflictLookup;
        Assert.Contains(a, detail.ConflictText);
        Assert.Contains("src/view.cs", detail.ConflictText);
        // A reload keeps the warning on screen while Git is asked again.
        var gone = false;
        detail.PropertyChanged += (_, e) => gone |= e.PropertyName == nameof(detail.Selected) && detail.Selected is not null && detail.ConflictText is null;
        detail.Reload();
        Assert.False(gone);
        Assert.Contains(a, detail.ConflictText);
        await detail.ConflictLookup;
        Assert.Contains(a, detail.ConflictText);

        var overview = new ActivityViewModel(_catalog.Activity, _catalog.Scorecard, _catalog.Conflicts,
            new DecisionsViewModel(_catalog.Decisions, _catalog.Repositories), _catalog.Standup);
        overview.Refresh();
        var row = Assert.Single(overview.Repositories);
        Assert.Equal(1, row.Overlaps);
        Assert.NotNull(row.OverlapText);
    }

    private Task<McpClient> Connect(string name) => McpClient.CreateAsync(
        new StdioClientTransport(new StdioClientTransportOptions
        {
            Command = "dotnet",
            Arguments = [Path.Combine(AppContext.BaseDirectory, "planstash.dll"), "mcp"],
            EnvironmentVariables = new Dictionary<string, string?> { ["PLANSTASH_DB"] = Path.Combine(_temp, "planstash.db") },
        }),
        new McpClientOptions { ClientInfo = new Implementation { Name = name, Version = "1.0" } });

    private static async Task<JsonElement> Call(McpClient client, string tool, object arguments)
    {
        var values = JsonSerializer.SerializeToElement(arguments).EnumerateObject()
            .ToDictionary(p => p.Name, p => (object?)p.Value);
        var result = await client.CallToolAsync(tool, values);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.False(result.IsError ?? false, text);
        return JsonElement.Parse(text);
    }
}
