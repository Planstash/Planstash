using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class SplitTests : IDisposable
{
    private const string Big = """
        # Payments

        Intro text.

        ## Rules

        - [ ] first
        - [x] second

        ### Edge cases

        Details.

        ## API

        ```markdown
        ## Not a heading
        ```

        Endpoint text.

        ## Rules ##
        Second rules section.
        """;

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-split-").FullName;
    private readonly TestCatalog _catalog;
    private readonly string _source;

    public SplitTests()
    {
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _source = _catalog.Plans.SavePlan("Payments", Big).Id;
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private PlanSummary Plan(string id) => _catalog.Plans.GetPlan(id).Plan;

    private static string Code(Action action) => Assert.Throws<PlanstashException>(action).Code;

    [Fact]
    public void ASectionRunsToTheNextHeadingOfTheSameOrHigherLevelAndCodeFencesAreSkipped()
    {
        var level2 = _catalog.Splits.Sections(_source, 2);
        Assert.Equal(["Rules", "API", "Rules"], level2.Select(s => s.Title));
        Assert.All(level2, s => Assert.Equal(2, s.Level));
        Assert.Contains("### Edge cases", level2[0].Markdown);
        Assert.DoesNotContain("API", level2[0].Markdown);
        Assert.Contains("Endpoint text.", level2[1].Markdown);
        Assert.Contains("## Not a heading", level2[1].Markdown);
        Assert.Equal("Second rules section.", level2[2].Markdown.Split('\n')[^1]);

        var whole = Assert.Single(_catalog.Splits.Sections(_source, 1));
        Assert.Equal("Payments", whole.Title);
        Assert.StartsWith("# Payments", whole.Markdown);
        Assert.Equal(["Edge cases"], _catalog.Splits.Sections(_source, 3).Select(s => s.Title));
    }

    [Fact]
    public void PartsWithTheirOwnTextBecomeOnePlanEachInOneGroupAndTheSourceIsNoteAndUnchanged()
    {
        var result = _catalog.Splits.Split(_source,
            [new("Rules", Markdown: "# Rules\n- [ ] a\n- [x] b"), new("API", Markdown: "# API")],
            group: "Payment flow");

        Assert.Equal(["Rules", "API"], result.Children.Select(c => c.Title));
        Assert.All(result.Children, c => Assert.Equal("Payment flow", c.Group));
        Assert.Equal("Payment flow", result.Plan.Group);
        Assert.Equal((1, 2), (result.Children[0].TasksDone, result.Children[0].TasksTotal));
        Assert.Equal(Big, _catalog.Plans.GetPlan(_source).Markdown);

        var note = Assert.Single(_catalog.Plans.GetPlan(_source).Notes);
        Assert.Contains($"{result.Children[0].Id} Rules", note.Body);
        Assert.Contains($"{result.Children[1].Id} API", note.Body);
    }

    [Fact]
    public void ANamedHeadingTakesItsSectionAndTheGroupIsTheSourceTitleWhenNoneIsGiven()
    {
        var result = _catalog.Splits.Split(_source, [new("Edges", Heading: "Edge cases"), new("Endpoint", Heading: "## API")]);

        Assert.Equal("Payments", result.Plan.Group);
        Assert.StartsWith("### Edge cases", _catalog.Plans.GetPlan(result.Children[0].Id).Markdown);
        Assert.Contains("Endpoint text.", _catalog.Plans.GetPlan(result.Children[1].Id).Markdown);
        Assert.DoesNotContain("Second rules", _catalog.Plans.GetPlan(result.Children[1].Id).Markdown);
    }

    [Fact]
    public void AHeadingThatIsMissingOrRepeatedIsRefused()
    {
        Assert.Equal("not_found", Code(() => _catalog.Splits.Split(_source, [new("X", Heading: "Missing")])));
        Assert.Equal("invalid_input", Code(() => _catalog.Splits.Split(_source, [new("X", Heading: "Rules")])));
        Assert.Single(_catalog.Plans.AllPlans());
    }

    [Fact]
    public void BadPartsAreRefused()
    {
        Assert.Equal("invalid_input", Code(() => _catalog.Splits.Split(_source, [])));
        Assert.Equal("invalid_input", Code(() => _catalog.Splits.Split(_source, [new(" ", Markdown: "x")])));
        Assert.Equal("invalid_input", Code(() => _catalog.Splits.Split(_source, [new("Both", Markdown: "x", Heading: "API")])));
        Assert.Equal("invalid_input", Code(() => _catalog.Splits.Split(_source, [new("Neither")])));
        Assert.Equal("invalid_input", Code(() => _catalog.Splits.Split(_source, [new("Blank", Markdown: "  ")])));
        Assert.Equal("invalid_input", Code(() => _catalog.Splits.Split(_source, [new("Long", Markdown: "x")], group: new string('g', 81))));
        Assert.Single(_catalog.Plans.AllPlans());
    }

    [Fact]
    public void ChainMakesEachPartWaitForThePreviousOne()
    {
        var parts = new[] { new SplitPart("One", Markdown: "# One"), new SplitPart("Two", Markdown: "# Two"), new SplitPart("Three", Markdown: "# Three") };
        var chained = _catalog.Splits.Split(_source, parts, chain: true).Children.Select(c => c.Id).ToList();
        Assert.Empty(Plan(chained[0]).BlockedBy);
        Assert.Equal([chained[0]], Plan(chained[1]).BlockedBy);
        Assert.Equal([chained[1]], Plan(chained[2]).BlockedBy);

        var loose = _catalog.Splits.Split(_source, parts).Children.Select(c => c.Id).ToList();
        Assert.All(loose, id => Assert.Empty(Plan(id).BlockedBy));
    }

    [Fact]
    public void AnExistingGroupIsReusedWhateverTheCase()
    {
        var other = _catalog.Plans.SavePlan("Other", "x").Id;
        _catalog.Relations.SetGroup(other, "payment flow");

        var result = _catalog.Splits.Split(_source, [new("API", Markdown: "# API")], group: "Payment Flow");

        Assert.Equal("payment flow", result.Children[0].Group);
        Assert.Equal("payment flow", result.Plan.Group);
        Assert.Equal("payment flow", Plan(other).Group);
        Assert.Single(_catalog.Relations.ListGroups());
    }

    [Fact]
    public void ARetryWithTheSameRequestIdMakesNoMorePlans()
    {
        var parts = new[] { new SplitPart("One", Markdown: "# One"), new SplitPart("Two", Markdown: "# Two") };
        var first = _catalog.Splits.Split(_source, parts, chain: true, requestId: "split-1");
        var before = _catalog.Plans.AllPlans().Count;

        var again = _catalog.Splits.Split(_source, parts, chain: true, requestId: "split-1");

        Assert.Equal(first.Children.Select(c => c.Id), again.Children.Select(c => c.Id));
        Assert.Equal(before, _catalog.Plans.AllPlans().Count);
        Assert.Single(_catalog.Relations.ListGroups());
        Assert.Equal(1, _catalog.Plans.GetPlan(_source).Notes.Count(n => n.Body.StartsWith("Split into", StringComparison.Ordinal)));

        Assert.Equal("conflict", Code(() => _catalog.Splits.Split(_source, parts, chain: false, requestId: "split-1")));
        Assert.Equal("conflict", Code(() => _catalog.Splits.Split(_source, parts[..1], chain: true, requestId: "split-1")));
        Assert.Equal(before, _catalog.Plans.AllPlans().Count);
    }

    [Fact]
    public void AClaimedSourceNeedsItsTokenFromAnAgent()
    {
        var claim = _catalog.Claims.Claim(_source, new("api session"), "mcp:codex");
        var parts = new[] { new SplitPart("One", Markdown: "# One") };

        Assert.Equal("claimed", Code(() => _catalog.Splits.Split(_source, parts, actor: "mcp:codex")));
        Assert.Equal("claimed", Code(() => _catalog.Splits.Split(_source, parts, actor: "mcp:other", claimToken: "wrong")));

        var result = _catalog.Splits.Split(_source, parts, actor: "mcp:codex", claimToken: claim.ClaimToken);
        Assert.Single(result.Children);
    }

    [Fact]
    public void AFileSourceGivesItsSectionsAndItsFileIsNeverWritten()
    {
        var tracked = Path.Combine(_temp, "tracked");
        Directory.CreateDirectory(Path.Combine(tracked, "api", ".git"));
        Directory.CreateDirectory(Path.Combine(tracked, "api", "plans"));
        var file = Path.Combine(tracked, "api", "plans", "big.md");
        File.WriteAllText(file, Big);
        _catalog.Scans.Scan(tracked);
        var fileSource = _catalog.Plans.AllPlans().Single(p => p.Source == PlanSource.File).Id;

        var result = _catalog.Splits.Split(fileSource, [new("API", Heading: "API")]);

        Assert.Equal(_catalog.Plans.GetPlan(fileSource).Plan.RepoId, result.Children[0].RepoId);
        Assert.Contains("Endpoint text.", _catalog.Plans.GetPlan(result.Children[0].Id).Markdown);
        Assert.Equal(Big, File.ReadAllText(file));
    }
}
