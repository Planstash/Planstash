using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class ClaimTests : IDisposable
{
    private const string Codex = "mcp:codex";
    private const string Claude = "mcp:claude";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-claim-").FullName;
    private readonly TestCatalog _catalog;
    private readonly string _id;

    public ClaimTests()
    {
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _id = _catalog.Plans.SavePlan("Login page", "# body").Id;
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private static string Code(Action action) => Assert.Throws<PlanstashException>(action).Code;

    private PlanDetail Detail() => _catalog.Plans.GetPlan(_id);

    [Fact]
    public void OneSessionHoldsAPlanUntilAnotherIsAskedToTakeOver()
    {
        var first = _catalog.Claims.Claim(_id, new("codex session", Branch: "login"), Codex);
        Assert.Equal(PlanStatus.InProgress, first.Plan.Status);
        Assert.Equal("login", first.Plan.Claim!.Branch);

        Assert.Equal("claimed", Code(() => _catalog.Claims.Claim(_id, new("claude session"), Claude)));
        // A second session of the same client is not the owner either.
        Assert.Equal("claimed", Code(() => _catalog.Claims.Claim(_id, new("other codex"), Codex)));
        Assert.Equal("claimed", Code(() => _catalog.Claims.AddNote(_id, "x", actor: Claude)));
        Assert.Equal("claimed", Code(() => _catalog.Plans.SetStatus(_id, PlanStatus.Closed, first.Plan.Revision, actor: Claude)));

        var renewed = _catalog.Claims.Claim(_id, new("codex session", Token: first.ClaimToken), Codex);
        Assert.Equal(first.ClaimToken, renewed.ClaimToken);

        var taken = _catalog.Claims.Claim(_id, new("claude session", Takeover: true), Claude);
        Assert.NotEqual(first.ClaimToken, taken.ClaimToken);
        Assert.Equal(NoteKind.Takeover, Detail().Notes[0].Kind);
        Assert.Equal("claim_lost", Code(() => _catalog.Claims.Release(_id, first.ClaimToken, "late", actor: Codex)));
    }

    [Fact]
    public void ReleaseHandsTheWorkToTheNextAgent()
    {
        var claim = _catalog.Claims.Claim(_id, new("codex session"), Codex);
        _catalog.Claims.AddNote(_id, "form done", NoteKind.Progress, claim.ClaimToken, actor: Codex);
        Assert.Equal("invalid_input", Code(() => _catalog.Claims.Release(_id, claim.ClaimToken, " ", actor: Codex)));

        var released = _catalog.Claims.Release(_id, claim.ClaimToken, "form done, validation next", actor: Codex);

        Assert.Null(released.Claim);
        Assert.Equal(PlanStatus.InProgress, released.Status);
        Assert.Equal("form done, validation next", _catalog.Claims.Claim(_id, new("claude session"), Claude).LastHandoff!.Body);
    }

    [Theory]
    [InlineData("Form done. Next: tests.", true)]
    [InlineData("I worked on the login form for a long while today and made quite a lot of progress on it overall", true)]
    [InlineData("Changed ClaimService.cs and PlanTools.cs for version 0.1.1 of the app, the tests still need work", true)]
    [InlineData("Giriş formu tamamlandı ve testleri yazıldı. Doğrulama adımında kaldım. Sırada hata mesajları var.", false)]
    [InlineData("- added the login form and its tests\n- stopped at the validation step\n- next: error messages", false)]
    public void AThinHandoffNoteIsAcceptedWithAWarning(string note, bool warned)
    {
        var claim = _catalog.Claims.Claim(_id, new("codex session"), Codex);

        var released = _catalog.Claims.Release(_id, claim.ClaimToken, note, actor: Codex);

        Assert.Null(released.Claim);
        Assert.Equal(warned, released.Warning is not null);
        Assert.Equal(note, _catalog.Claims.ListNotes(_id, 1)[0].Body);
    }

    [Fact]
    public void ClosingEndsTheClaimAndClosedPlansCannotBeClaimed()
    {
        var claim = _catalog.Claims.Claim(_id, new("codex session"), Codex);

        var closed = _catalog.Plans.SetStatus(_id, PlanStatus.Closed, claim.Plan.Revision, actor: Codex, claimToken: claim.ClaimToken);

        Assert.Null(closed.Claim);
        Assert.Equal("invalid_input", Code(() => _catalog.Claims.Claim(_id, new("claude session"), Claude)));
    }

    [Fact]
    public void ASessionThatLostItsTokenGetsANewOneInTheSameWorktree()
    {
        var first = _catalog.Claims.Claim(_id, new("codex", Worktree: "/code/app"), Codex);

        Assert.Equal("claimed", Code(() => _catalog.Claims.Claim(_id, new("claude", Worktree: "/code/app", Resume: true), Claude)));
        Assert.Equal("claimed", Code(() => _catalog.Claims.Claim(_id, new("codex", Worktree: "/other", Resume: true), Codex)));
        var again = _catalog.Claims.Claim(_id, new("codex", Worktree: "/code/app", Resume: true), Codex);

        Assert.NotEqual(first.ClaimToken, again.ClaimToken);
        Assert.Equal("claim_lost", Code(() => _catalog.Claims.Release(_id, first.ClaimToken, "old", actor: Codex)));
    }

    [Fact]
    public void SavedPlansCanBeRewrittenWithTheirRevision()
    {
        var claim = _catalog.Claims.Claim(_id, new("codex"), Codex);

        Assert.Equal("claimed", Code(() => _catalog.Plans.UpdatePlan(_id, "- [x] a", claim.Plan.Revision, actor: Claude)));
        var updated = _catalog.Plans.UpdatePlan(_id, "- [x] a\n- [ ] b", claim.Plan.Revision, actor: Codex, claimToken: claim.ClaimToken);

        Assert.Equal((1, 2), (updated.TasksDone, updated.TasksTotal));
        Assert.Equal("conflict", Code(() => _catalog.Plans.UpdatePlan(_id, "other", claim.Plan.Revision, actor: Codex, claimToken: claim.ClaimToken)));
        Assert.StartsWith("- [x] a", Detail().Markdown);
    }

    [Fact]
    public void TheUserCanAlwaysRelease()
    {
        _catalog.Claims.Claim(_id, new("codex session"), Codex);

        Assert.Null(_catalog.Claims.ForceRelease(_id).Claim);
        Assert.Equal("user", Detail().Notes[0].Actor);
    }

    [Fact]
    public void AnExpiredClaimIsShownAsStaleAndCanBeReplaced()
    {
        _catalog.Claims.Claim(_id, new("codex session"), Codex);
        _catalog.ExpireClaims();

        Assert.True(Detail().Plan.Claim!.IsStale);
        Assert.Equal(PlanStatus.InProgress, Detail().Plan.Status);
        Assert.Equal("claude session", _catalog.Claims.Claim(_id, new("claude session"), Claude).Plan.Claim!.SessionLabel);
    }

    [Fact]
    public async Task OnlyOneOfManyParallelClaimsWins()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(() =>
        {
            using var other = new TestCatalog(Path.Combine(_temp, "planstash.db"));
            try
            {
                other.Claims.Claim(_id, new($"session {i}"), Codex);
                return "won";
            }
            catch (PlanstashException e)
            {
                return e.Code;
            }
        })));

        Assert.Single(results, "won");
        Assert.All(results.Where(r => r != "won"), r => Assert.Contains(r, new[] { "claimed", "busy" }));
    }
}
