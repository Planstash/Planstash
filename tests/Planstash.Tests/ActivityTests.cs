using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class ActivityTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-activity-").FullName;
    private readonly TestCatalog _catalog;
    private readonly string _root;

    public ActivityTests()
    {
        _root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "PLAN.md"), "---\nstatus: closed\n---\n# Old and done");
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(_root);
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    [Fact]
    public void FindingAFileIsNeitherOpeningNorClosingWork()
    {
        var summary = _catalog.Activity.Summarize(1);

        Assert.Equal((0, 0), (summary.Opened, summary.Closed));
        Assert.Empty(_catalog.Activity.Recent());
        Assert.Equal(ActivityKind.Found, Assert.Single(_catalog.Activity.Recent(includeReadsAndFound: true)).Kind);
    }

    [Fact]
    public void CountsWorkByDayAndClientAndKeepsReadsOutByDefault()
    {
        var plan = _catalog.Plans.SavePlan("Task", "x", actor: "mcp:codex");
        var claim = _catalog.Claims.Claim(plan.Id, new("session"), "mcp:codex");
        _catalog.Claims.Release(plan.Id, claim.ClaimToken, "done", PlanStatus.Closed, "mcp:codex");
        _catalog.Accesses.RecordAccess(plan.Id, "mcp:claude");

        var summary = _catalog.Activity.Summarize(7);

        Assert.Equal((1, 1, 0), (summary.Opened, summary.Closed, summary.InProgress));
        Assert.Equal((1, 1), (summary.Daily[^1].Opened, summary.Daily[^1].Closed));
        Assert.Equal(7, summary.Daily.Count);
        var codex = Assert.Single(summary.Actors);
        Assert.Equal(("mcp:codex", 1), (codex.Actor, codex.Closed));
        Assert.DoesNotContain(_catalog.Activity.Recent(), e => e.Kind == ActivityKind.Read);
        Assert.Contains(_catalog.Activity.Recent(), e => e.Kind == ActivityKind.Claim);
        Assert.Contains(_catalog.Activity.Recent(includeReadsAndFound: true), e => e.Kind == ActivityKind.Read);
    }

    [Fact]
    public void OldReadsAreForgottenAndRecentOnesKept()
    {
        var plan = _catalog.Plans.SavePlan("Task", "x");
        _catalog.Accesses.RecordAccess(plan.Id, "mcp:claude");

        _catalog.Accesses.Prune(TimeSpan.FromDays(90));
        Assert.Single(_catalog.Accesses.ListAccesses(plan.Id));

        _catalog.Accesses.Prune(TimeSpan.FromDays(-1));
        Assert.Empty(_catalog.Accesses.ListAccesses(plan.Id));
    }

    [Fact]
    public void EachRepositoryReportsWhereItStands()
    {
        var api = _catalog.Plans.SavePlan("Api", "x");
        var web = _catalog.Plans.SavePlan("Web", "x");
        _catalog.Relations.AddDependency(web.Id, api.Id);
        _catalog.Claims.Claim(api.Id, new("session"), "mcp:codex");

        var statuses = _catalog.Activity.Repositories();

        var loose = statuses.Single(r => r.RepoId is null);
        Assert.Equal((1, 1, 1), (loose.Open, loose.InProgress, loose.Blocked));
        Assert.Equal(["mcp:codex"], loose.Holders);
        Assert.Contains(statuses, r => r.Repo == "notes");
    }

    [Fact]
    public void AnAbandonedClaimShowsAsStuck()
    {
        var plan = _catalog.Plans.SavePlan("Task", "x");
        _catalog.Claims.Claim(plan.Id, new("session"), "mcp:codex");
        Assert.Empty(_catalog.Activity.Summarize(1).Stuck);

        _catalog.ExpireClaims();

        Assert.True(Assert.Single(_catalog.Activity.Summarize(1).Stuck).HasStaleClaim);
    }

    [Fact]
    public void HistoryOfARemovedFolderStaysAndIsMarkedHidden()
    {
        _catalog.Repositories.RemoveRoot(_root);

        Assert.True(Assert.Single(_catalog.Activity.Recent(includeReadsAndFound: true)).IsHidden);
    }
}
