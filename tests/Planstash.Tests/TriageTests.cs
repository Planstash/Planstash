using Planstash.Core.Models;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class TriageTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-triage-").FullName;
    private readonly TestCatalog _catalog;

    public TriageTests()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "PLAN.md"), "# Statusless");
        File.WriteAllText(Path.Combine(root, "old-plan.md"), "---\nstatus: closed\n---\n# Finished");
        _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        _catalog.Scans.Scan(root);
        _catalog.Plans.SavePlan("Fresh", "x");
    }

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    [Fact]
    public void OnlyStatuslessOrStalePlansAreAskedAboutAndAnswersAreSaved()
    {
        var triage = new TriageViewModel(_catalog.Plans);
        Assert.Equal("Statusless", triage.Title);

        triage.MarkCommand.Execute(PlanStatus.Cancelled);

        Assert.False(triage.HasPlan);
        Assert.Equal(PlanStatus.Cancelled, _catalog.Plans.AllPlans().Single(p => p.Title == "Statusless").Status);
    }
}
