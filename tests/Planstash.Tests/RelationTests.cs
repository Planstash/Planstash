using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class RelationTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-links-").FullName;
    private readonly TestCatalog _catalog;
    private readonly string _backend;
    private readonly string _frontend;

    public RelationTests()
    {
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _backend = _catalog.Plans.SavePlan("Payment API", "x").Id;
        _frontend = _catalog.Plans.SavePlan("Payment screen", "x").Id;
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private PlanSummary Plan(string id) => _catalog.Plans.GetPlan(id).Plan;

    [Fact]
    public void APlanIsBlockedUntilWhatItWaitsForIsClosedAndThenSeesWhatWasLeft()
    {
        _catalog.Relations.AddDependency(_frontend, _backend);
        Assert.Equal([_backend], Plan(_frontend).BlockedBy);

        var claim = _catalog.Claims.Claim(_backend, new("api session"), "mcp:codex");
        _catalog.Claims.AddNote(_backend, "POST /pay returns 202", claimToken: claim.ClaimToken, branch: "pay", headCommit: "abc",
            actor: "mcp:codex");
        _catalog.Plans.SetStatus(_backend, PlanStatus.Closed, claim.Plan.Revision, "merged", "mcp:codex", claim.ClaimToken);

        Assert.Empty(Plan(_frontend).BlockedBy);
        var dependency = Assert.Single(_catalog.Plans.GetPlan(_frontend).Dependencies);
        Assert.Equal(("merged", "POST /pay returns 202", "abc"),
            (dependency.ClosingNote, dependency.LastHandoff!.Body, dependency.LastHandoff.HeadCommit));
        Assert.Equal(_frontend, Assert.Single(_catalog.Plans.GetPlan(_backend).Dependents).Id);
    }

    [Fact]
    public void CyclesAndSelfDependenciesAreRefused()
    {
        var third = _catalog.Plans.SavePlan("Release", "x").Id;
        _catalog.Relations.AddDependency(_frontend, _backend);
        _catalog.Relations.AddDependency(third, _frontend);

        foreach (var (id, dependsOn) in new[] { (_backend, third), (_backend, _backend), (_backend, _frontend) })
            Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => _catalog.Relations.AddDependency(id, dependsOn)).Code);

        _catalog.Relations.RemoveDependency(_frontend, _backend);
        _catalog.Relations.AddDependency(_backend, _frontend);
    }

    [Fact]
    public void GroupsCountProgressAndFilterTheList()
    {
        _catalog.Relations.SetGroup(_backend, "Payment flow");
        _catalog.Relations.SetGroup(_frontend, "payment FLOW");
        var group = Assert.Single(_catalog.Relations.ListGroups());
        Assert.Equal(("Payment flow", 0, 2), (group.Name, group.Done, group.Total));

        _catalog.Plans.SetStatus(_backend, PlanStatus.Closed, Plan(_backend).Revision);

        Assert.Equal(1, Assert.Single(_catalog.Relations.ListGroups()).Done);
        Assert.Equal(2, _catalog.Plans.ListPlans(group: "Payment Flow").Total);
        _catalog.Relations.SetGroup(_backend, null);
        _catalog.Relations.SetGroup(_frontend, "");
        Assert.Empty(_catalog.Relations.ListGroups());
    }

    [Fact]
    public void UnfinishedHighPriorityPlansLeadTheListAcrossPages()
    {
        var third = _catalog.Plans.SavePlan("Release", "x").Id;
        _catalog.Relations.SetPriority(_backend, PlanPriority.High);

        var first = _catalog.Plans.ListPlans(limit: 1);
        var second = _catalog.Plans.ListPlans(limit: 1, cursor: first.NextCursor);
        var last = _catalog.Plans.ListPlans(limit: 1, cursor: second.NextCursor);
        Assert.Equal([_backend, third, _frontend], new[] { first, second, last }.Select(p => Assert.Single(p.Plans).Id));
        Assert.Null(last.NextCursor);
        Assert.Equal(_backend, Assert.Single(_catalog.Plans.ListPlans(priority: PlanPriority.High).Plans).Id);

        // Finished work does not stay on top.
        _catalog.Plans.SetStatus(_backend, PlanStatus.Closed, Plan(_backend).Revision);
        Assert.Equal([third, _frontend, _backend], _catalog.Plans.AllPlans().Select(p => p.Id));
    }

    [Fact]
    public void WhatIsNextSkipsHeldAndBlockedPlansAndPrefersHandedOverWork()
    {
        string[] Next() => _catalog.Plans.ReadyPlans(limit: 20).Select(r => r.Plan.Id).ToArray();
        var third = _catalog.Plans.SavePlan("Release", "x").Id;
        _catalog.Relations.AddDependency(_frontend, _backend);
        // The API goes first: another plan waits for it.
        Assert.Equal([_backend, third], Next());
        Assert.Equal(1, _catalog.Plans.ReadyPlans()[0].Unblocks);

        var claim = _catalog.Claims.Claim(third, new("release session"), "mcp:codex");
        Assert.Equal([_backend], Next());

        _catalog.Claims.Release(third, claim.ClaimToken, "half done", null, "mcp:codex");
        Assert.Equal([third, _backend], Next());
        Assert.True(_catalog.Plans.ReadyPlans()[0].HandedOver);

        _catalog.Relations.SetPriority(_backend, PlanPriority.High);
        Assert.Equal([_backend, third], Next());

        // Set in progress by hand, without a handoff: somebody may be on it.
        _catalog.Plans.SetStatus(_backend, PlanStatus.InProgress, Plan(_backend).Revision);
        Assert.Equal([third], Next());
    }

    [Fact]
    public void TagsAreNormalizedFilterTheListAndAreNotAPriority()
    {
        _catalog.Relations.ChangeTags(_backend, ["#Backend", "api", "backend"]);
        _catalog.Relations.ChangeTags(_backend, ["api"]);
        Assert.Equal(["api", "backend"], Plan(_backend).Tags);
        Assert.Single(_catalog.Claims.ListNotes(_backend), n => n.Kind == NoteKind.Change);
        Assert.Equal(_backend, Assert.Single(_catalog.Plans.ListPlans(tags: ["API", "backend"]).Plans).Id);
        Assert.Empty(_catalog.Plans.ListPlans(tags: ["api", "web"]).Plans);

        foreach (var bad in new[] { "high", "two words", "", new string('x', 33) })
            Assert.Equal("invalid_input",
                Assert.Throws<PlanstashException>(() => _catalog.Relations.ChangeTags(_backend, [bad])).Code);
        Assert.Throws<PlanstashException>(() => _catalog.Relations.ChangeTags(_backend, [.. Enumerable.Range(0, 7).Select(i => $"t{i}")]));

        _catalog.Relations.ChangeTags(_backend, remove: ["API", "backend"]);
        Assert.Empty(Plan(_backend).Tags);
    }

    [Fact]
    public void PriorityChangesAreRecordedOnce()
    {
        _catalog.Relations.SetPriority(_backend, PlanPriority.High, "mcp:claude");
        _catalog.Relations.SetPriority(_backend, PlanPriority.High, "mcp:claude");

        Assert.Equal(PlanPriority.High, Plan(_backend).Priority);
        Assert.Single(_catalog.Claims.ListNotes(_backend), n => n.Kind == NoteKind.Change);
        Assert.Equal("invalid_input", Assert.Throws<PlanstashException>(() => _catalog.Relations.SetPriority(_backend, "urgent")).Code);
    }
}
