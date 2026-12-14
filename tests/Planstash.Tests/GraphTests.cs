using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class GraphTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-graph-").FullName;
    private readonly TestCatalog _catalog;

    public GraphTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private string Plan(string title, params string[] waitsFor)
    {
        var id = _catalog.Plans.SavePlan(title, "x").Id;
        foreach (var other in waitsFor) _catalog.Relations.AddDependency(id, other);
        return id;
    }

    private void Close(string id) =>
        _catalog.Plans.SetStatus(id, PlanStatus.Closed, _catalog.Plans.GetPlan(id).Plan.Revision);

    [Fact]
    public void BlocksCountsEveryUnfinishedPlanDownTheChainOnce()
    {
        var api = Plan("API");
        var screen = Plan("Screen", api);
        var docs = Plan("Docs", api);
        var release = Plan("Release", screen, docs);
        Plan("Alone");

        var graph = _catalog.Relations.Graph();

        Assert.Equal([(api, 3), (screen, 1), (docs, 1), (release, 0)], graph.Nodes.Select(n => (n.Plan.Id, n.Blocks)));
        Assert.Equal(1, graph.Unlinked);
        Assert.Contains(new GraphEdge(api, screen), graph.Edges);
        Assert.Equal(4, graph.Edges.Count);
    }

    [Fact]
    public void AFinishedPlanBlocksNothingAndEndsTheChain()
    {
        var api = Plan("API");
        var screen = Plan("Screen", api);
        var release = Plan("Release", screen);
        Close(screen);

        var blocks = _catalog.Relations.Graph().Nodes.ToDictionary(n => n.Plan.Id, n => n.Blocks);

        Assert.Equal((0, 0, 0), (blocks[api], blocks[screen], blocks[release]));
    }

    [Fact]
    public void AGroupShowsTheWholeChainsItsPlansBelongTo()
    {
        var schema = Plan("Schema");
        var api = Plan("API", schema);
        var screen = Plan("Screen", api);
        var other = Plan("Report", schema);
        _catalog.Relations.SetGroup(api, "Payments");

        var graph = _catalog.Relations.Graph("payments");

        Assert.Equal([(schema, false), (api, true), (screen, false)], graph.Nodes.Select(n => (n.Plan.Id, n.InScope)));
        Assert.DoesNotContain(graph.Nodes, n => n.Plan.Id == other);
        Assert.Equal(0, graph.Unlinked);
    }

    [Fact]
    public void ARepositoryHasItsOwnGraph()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_temp, "web", "plans")).Parent!.FullName;
        File.WriteAllText(Path.Combine(folder, "plans", "screen.md"), "# Screen\n");
        Directory.CreateDirectory(Path.Combine(folder, ".git"));
        _catalog.Scans.Scan(folder);
        var repo = Assert.Single(_catalog.Repositories.ListRepositories()).Id;
        var screen = _catalog.Plans.AllPlans().Single(p => p.RepoId == repo).Id;
        var api = Plan("API");
        _catalog.Relations.AddDependency(screen, api);
        Plan("Elsewhere", Plan("Other"));

        var graph = _catalog.Relations.Graph(repoId: repo);

        Assert.Equal([(screen, true), (api, false)], graph.Nodes.OrderByDescending(n => n.InScope).Select(n => (n.Plan.Id, n.InScope)));
    }

    [Fact]
    public void TheViewHighlightsTheTopBlockerAndKeepsSkippingLinesInTheirOwnSlot()
    {
        var api = Plan("API");
        var screen = Plan("Screen", api);
        var release = Plan("Release", screen, api);
        var model = new GraphViewModel(_catalog.Relations, _catalog.Repositories);

        model.Show(null, null);

        var rows = model.Nodes.ToDictionary(n => n.Id);
        Assert.Equal(api, Assert.Single(model.Nodes, n => n.IsTopBlocker).Id);
        Assert.Contains(api, model.Summary);
        Assert.True(rows[api].X < rows[screen].X && rows[screen].X < rows[release].X);
        var skipping = Assert.Single(model.Lines, l => l.Points.Count > 2);
        // Where the line passes the middle column it is below the plan there, not behind it.
        Assert.True(skipping.Points[1].Y > rows[screen].Y + GraphViewModel.NodeHeight);
    }

    [Fact]
    public void WithoutDependenciesTheViewIsEmptyAndAGroupChosenBeforeStaysChosen()
    {
        var api = Plan("API");
        _catalog.Relations.SetGroup(api, "Payments");
        var model = new GraphViewModel(_catalog.Relations, _catalog.Repositories);

        model.Show("Payments", null);
        Assert.True(model.IsEmpty);
        Assert.NotNull(model.UnlinkedText);

        Plan("Screen", api);
        model.Refresh();
        Assert.Equal("Payments", model.SelectedScope!.Group);
        Assert.Equal(2, model.Nodes.Count);
    }
}
