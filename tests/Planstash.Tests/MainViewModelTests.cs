using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class MainViewModelTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-main-").FullName;
    private readonly TestCatalog _catalog;

    public MainViewModelTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private MainViewModel Model() => new(
        _catalog.Plans, _catalog.Repositories, _catalog.Accesses, _catalog.Scans, _catalog.Claims, _catalog.Relations, _catalog.Commits);

    [Fact]
    public void AStatusConflictKeepsTheTypedNote()
    {
        var plan = _catalog.Plans.SavePlan("Shared", "x");
        var model = Model();
        model.Selected = Assert.Single(model.Rows);
        model.Note = "half typed";
        _catalog.Plans.SetStatus(plan.Id, PlanStatus.InProgress, plan.Revision, actor: "mcp:codex");

        model.ApplyStatusCommand.Execute(PlanStatus.Closed);

        Assert.Equal("half typed", model.Note);
        Assert.Equal(PlanStatus.InProgress, _catalog.Plans.GetPlan(plan.Id).Plan.Status);
    }

    [Fact]
    public void MarkingSeveralGoesOnPastAPlanThatChanged()
    {
        for (var i = 0; i < 3; i++) _catalog.Plans.SavePlan($"Plan {i}", "x");
        var model = Model();
        var rows = model.Rows.ToList();
        _catalog.Plans.SetStatus(rows[1].Id, PlanStatus.InProgress, 1, actor: "mcp:codex");

        model.SetMany(rows, PlanStatus.Closed);

        Assert.Equal([PlanStatus.Closed, PlanStatus.InProgress, PlanStatus.Closed],
            rows.Select(r => _catalog.Plans.GetPlan(r.Id).Plan.Status));
    }

    [Fact]
    public void TheMissingFilterIsLeftByAStatusOrWhenNothingIsMissing()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "PLAN.md");
        File.WriteAllText(file, "# Lost");
        _catalog.Scans.Scan(root);
        _catalog.Plans.SavePlan("Kept", "x");
        File.Delete(file);
        _catalog.Scans.Scan(root);
        var model = Model();

        model.ShowMissing = true;
        Assert.Equal("Lost", Assert.Single(model.Rows).Title);
        model.ToggleStatusCommand.Execute(model.Counters[0]);
        Assert.False(model.ShowMissing);
        Assert.Equal("Kept", Assert.Single(model.Rows).Title);

        model.ShowMissing = true;
        File.WriteAllText(file, "# Lost");
        _catalog.Scans.Scan(root);
        model.Reload();
        Assert.False(model.ShowMissing);
        Assert.Equal(2, model.Rows.Count);
    }
}
