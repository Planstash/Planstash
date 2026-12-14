using Planstash.Core.Exceptions;

namespace Planstash.Tests;

public sealed class SimilarPlanTests : IDisposable
{
    private const string Title = "Fix login redirect loop";
    private const string Text =
        "Users bounce between /login and /dashboard after the session cookie expires. Clear the stale cookie and redirect once to the requested page.";

    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-similar-").FullName;
    private readonly TestCatalog _catalog;

    public SimilarPlanTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private string Folder(string name)
    {
        var folder = Path.Combine(_temp, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public void OnlyPlansOfTheGivenRepositoryAreCompared()
    {
        var one = Folder("one");
        var two = Folder("two");
        _catalog.Scans.Scan(one);
        _catalog.Scans.Scan(two);
        var repos = _catalog.Repositories.ListRepositories();
        var inOne = repos.Single(r => r.Path == one).Id;
        var inTwo = repos.Single(r => r.Path == two).Id;
        var first = _catalog.Plans.SavePlan(Title, Text, inOne).Id;
        var second = _catalog.Plans.SavePlan(Title, Text, inTwo).Id;

        var inRepository = _catalog.Plans.FindSimilar(Title, Text, inOne);
        var everywhere = _catalog.Plans.FindSimilar(Title, Text, null);

        Assert.Equal([first], inRepository.Select(s => s.Id));
        Assert.Equal([first, second], everywhere.Select(s => s.Id).Order());
    }

    [Fact]
    public void ClosedAndCancelledPlansAreNotCompared()
    {
        var saved = _catalog.Plans.SavePlan(Title, Text);
        _catalog.Plans.SetStatus(saved.Id, "closed", saved.Revision, "done");

        Assert.Empty(_catalog.Plans.FindSimilar(Title, Text));
    }

    [Fact]
    public void AFilePlanIsComparedWithItsTextOnDisk()
    {
        var root = Folder("notes");
        File.WriteAllText(Path.Combine(root, "PLAN.md"), $"# {Title}\n\n{Text}\n");
        _catalog.Scans.Scan(root);
        var repo = _catalog.Repositories.ListRepositories().Single(r => r.Path == root).Id;

        var similar = _catalog.Plans.FindSimilar(Title, Text, repo);

        Assert.Single(similar);
        Assert.Equal(1, similar[0].Score);
    }

    [Fact]
    public void AtMostThreeCandidatesAreReturnedBestFirst()
    {
        for (var i = 0; i < 5; i++) _catalog.Plans.SavePlan(Title, i == 0 ? "Other words entirely here" : Text);

        var similar = _catalog.Plans.FindSimilar(Title, Text);

        Assert.Equal(3, similar.Count);
        Assert.Equal(similar.OrderByDescending(s => s.Score).ThenBy(s => s.Id, StringComparer.Ordinal).Select(s => s.Id), similar.Select(s => s.Id));
    }

    [Fact]
    public void RejectingSavesNothingAndListsTheCandidates()
    {
        var existing = _catalog.Plans.SavePlan(Title, Text).Id;

        var error = Assert.Throws<PlanstashException>(() =>
            _catalog.Plans.SavePlanWithSimilar(Title, Text, null, null, "tester", rejectSimilar: true));

        Assert.Equal("duplicate_suspected", error.Code);
        Assert.Equal(existing, Assert.Single(error.Similar!).Id);
        Assert.Equal(1, _catalog.Plans.ListPlans().Total);
    }

    [Fact]
    public void SavingKeepsThePlanAndReportsTheCandidates()
    {
        var existing = _catalog.Plans.SavePlan(Title, Text).Id;

        var result = _catalog.Plans.SavePlanWithSimilar(Title, Text, null, null, "tester", rejectSimilar: false);

        Assert.NotEqual(existing, result.Plan.Id);
        Assert.Equal(existing, Assert.Single(result.Similar).Id);
        Assert.Equal(2, _catalog.Plans.ListPlans().Total);
    }

    [Fact]
    public void ARetryOfAKnownRequestIsNeverRefusedAsADuplicate()
    {
        var first = _catalog.Plans.SavePlanWithSimilar(Title, Text, null, "retry-1", "tester", rejectSimilar: true);
        var retry = _catalog.Plans.SavePlanWithSimilar(Title, Text, null, "retry-1", "tester", rejectSimilar: true);

        Assert.Equal(first.Plan.Id, retry.Plan.Id);
        Assert.Empty(retry.Similar);
        Assert.Equal(1, _catalog.Plans.ListPlans().Total);
    }
}
