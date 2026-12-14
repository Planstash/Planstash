using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class AgentScorecardTests : IDisposable
{
    private const string FullHandoff =
        "Added the login form and its validation tests. Stopped before the password reset flow. Next: wire the reset email.";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-scorecard-").FullName;
    private readonly TestCatalog _catalog;

    public AgentScorecardTests()
    {
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private Dictionary<string, AgentScore> Scores(int days = 7) =>
        _catalog.Scorecard.Scorecard(days).ToDictionary(s => s.Agent);

    private PlanSummary Plan(string title) => _catalog.Plans.SavePlan(title, "x");

    // Claims a new plan as the actor and closes it with the note.
    private void ClaimAndClose(string actor, string title, string note)
    {
        var plan = Plan(title);
        var claim = _catalog.Claims.Claim(plan.Id, new("session"), actor);
        _catalog.Claims.Release(plan.Id, claim.ClaimToken, note, PlanStatus.Closed, actor);
    }

    [Fact]
    public void AnEmptyCatalogHasNoAgents()
    {
        Assert.Empty(_catalog.Scorecard.Scorecard(7));
    }

    [Fact]
    public void CountsClosuresReopensAndHandoffsPerAgentName()
    {
        var plan = Plan("Login");
        var claim = _catalog.Claims.Claim(plan.Id, new("session"), "mcp:codex");
        var closed = _catalog.Claims.Release(plan.Id, claim.ClaimToken, FullHandoff, PlanStatus.Closed, "mcp:codex");
        _catalog.Plans.SetStatus(plan.Id, PlanStatus.Open, closed.Revision, actor: "user");
        ClaimAndClose("mcp:claude", "Export", "Done.");

        var scores = Scores();

        Assert.Equal((1, 1, 1, 0), (scores["mcp:codex"].PlansClosed, scores["mcp:codex"].ClosuresReopened,
            scores["mcp:codex"].HandoffsReleased, scores["mcp:codex"].ShortHandoffs));
        Assert.Equal(1.0, scores["mcp:codex"].ReopenRate);
        Assert.Equal((1, 0, 1, 1), (scores["mcp:claude"].PlansClosed, scores["mcp:claude"].ClosuresReopened,
            scores["mcp:claude"].HandoffsReleased, scores["mcp:claude"].ShortHandoffs));
        Assert.Equal(0.0, scores["mcp:claude"].ReopenRate);
        Assert.DoesNotContain("user", scores.Keys);
    }

    [Fact]
    public void AClaimIsStaleWhenItExpiresWithoutAHandoff()
    {
        var abandoned = Plan("Abandoned");
        _catalog.Claims.Claim(abandoned.Id, new("codex session"), "mcp:codex");
        ClaimAndClose("mcp:codex", "Released", FullHandoff);
        _catalog.ExpireClaims();
        var live = Plan("Live");
        _catalog.Claims.Claim(live.Id, new("claude session"), "mcp:claude");

        var scores = Scores();

        Assert.Equal(1, scores["mcp:codex"].StaleClaims);
        Assert.Equal(0, scores["mcp:claude"].StaleClaims);
    }

    [Fact]
    public void MedianClaimToCloseIsTheMiddleOfTheClosersCycles()
    {
        var first = Plan("Three days");
        var firstClaim = _catalog.Claims.Claim(first.Id, new("session"), "mcp:codex");
        _catalog.AgeClaimLog(3);
        var second = Plan("Just now");
        var secondClaim = _catalog.Claims.Claim(second.Id, new("session"), "mcp:codex");
        _catalog.Claims.Release(first.Id, firstClaim.ClaimToken, FullHandoff, PlanStatus.Closed, "mcp:codex");
        _catalog.Claims.Release(second.Id, secondClaim.ClaimToken, FullHandoff, PlanStatus.Closed, "mcp:codex");

        var median = Scores()["mcp:codex"].MedianClaimToClose;

        Assert.NotNull(median);
        Assert.InRange(median.Value.TotalDays, 1.49, 1.51);
    }

    [Fact]
    public void ClosuresOutsideThePeriodAreLeftOut()
    {
        ClaimAndClose("mcp:codex", "Old", FullHandoff);
        _catalog.AgeHistory(10);

        Assert.Equal(0, Scores(7)["mcp:codex"].PlansClosed);
        Assert.Equal(1, Scores(30)["mcp:codex"].PlansClosed);
    }
}
