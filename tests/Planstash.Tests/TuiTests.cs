using Planstash.Cli.Tui;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class TuiTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-tui-").FullName;
    private readonly TestCatalog _catalog;

    public TuiTests()
    {
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Plans.SavePlan("First", "alpha text");
        _catalog.Plans.SavePlan("Second", "beta text");
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    [Fact]
    public void ListsSearchesFiltersAndChangesStatus()
    {
        var model = new TuiModel(_catalog.Plans, _catalog.Relations);
        model.Reload();
        Assert.Equal(2, model.Rows.Count);
        Assert.Contains("beta text", model.Detail(0));

        model.Search = "alpha";
        model.Reload();
        model.SetStatus(0, PlanStatus.Closed);
        Assert.Equal("PL-1: closed", model.Message);

        model.Search = "";
        model.NextFilter();
        Assert.Equal((PlanStatus.Open, "Second"), (model.Filter, Assert.Single(model.Plans).Title));
        Assert.Equal("", model.Detail(5));
    }

    [Fact]
    public void ArchivedPlansHaveTheirOwnFilter()
    {
        var model = new TuiModel(_catalog.Plans, _catalog.Relations);
        model.Reload();
        model.SetStatus(0, PlanStatus.Closed);
        _catalog.AgeHistory(31);
        model.Reload();
        Assert.Single(model.Plans);

        while (model.Filter != "archived") model.NextFilter();

        Assert.True(Assert.Single(model.Plans).Archived);
    }
}
