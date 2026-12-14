using Planstash.Core.Exceptions;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class ArchiveTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-archive-").FullName;
    private readonly TestCatalog _catalog;

    public ArchiveTests() => _catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));

    public void Dispose()
    {
        _catalog.Dispose();
        Directory.Delete(_temp, recursive: true);
    }

    private PlanSummary Saved(string title, string status)
    {
        var plan = _catalog.Plans.SavePlan(title, "text of " + title);
        return _catalog.Plans.SetStatus(plan.Id, status, plan.Revision);
    }

    private IEnumerable<string> Listed(string? query = null, bool archived = false) =>
        _catalog.Plans.ListPlans(query: query, archived: archived).Plans.Select(p => p.Title).Order();

    [Fact]
    public void PlansFinishedLongAgoLeaveTheListButCanStillBeFound()
    {
        Saved("Done", PlanStatus.Closed);
        Saved("Dropped", PlanStatus.Cancelled);
        _catalog.Plans.SavePlan("Waiting", "x");
        _catalog.AgeHistory(31);
        Saved("Just done", PlanStatus.Closed);

        Assert.Equal(["Just done", "Waiting"], Listed());
        Assert.Equal(["Done", "Dropped"], Listed(archived: true));
        Assert.Equal(["Done"], Listed("text of Done"));
        Assert.Equal(4, _catalog.Plans.AllPlans().Count);
    }

    [Fact]
    public void ReopeningBringsAPlanBackAndCancellingAClosedOneDoesNotRestartTheClock()
    {
        var closed = Saved("Done", PlanStatus.Closed);
        _catalog.AgeHistory(31);

        var cancelled = _catalog.Plans.SetStatus(closed.Id, PlanStatus.Cancelled, closed.Revision);
        Assert.True(cancelled.Archived);

        var reopened = _catalog.Plans.SetStatus(closed.Id, PlanStatus.Open, cancelled.Revision);
        Assert.False(reopened.Archived);
        Assert.False(_catalog.Plans.SetStatus(closed.Id, PlanStatus.Closed, reopened.Revision).Archived);
    }

    [Fact]
    public void TheDaysCanBeChangedOrArchivingTurnedOff()
    {
        Saved("Done", PlanStatus.Closed);
        _catalog.AgeHistory(10);
        Assert.Equal(30, _catalog.Plans.ArchiveAfterDays());
        Assert.Equal(["Done"], Listed());

        _catalog.Plans.SetArchiveAfterDays(7);
        Assert.Equal(["Done"], Listed(archived: true));

        _catalog.Plans.SetArchiveAfterDays(0);
        Assert.Equal((0, "Done"), (_catalog.Plans.ArchiveAfterDays(), Assert.Single(Listed())));
        Assert.Throws<PlanstashException>(() => _catalog.Plans.SetArchiveAfterDays(-1));
    }

    [Fact]
    public void AFileFoundAlreadyClosedCountsFromWhenItWasLastWritten()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        var old = Path.Combine(root, "PLAN.md");
        File.WriteAllText(old, "---\nstatus: done\n---\n# Old");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-90));

        _catalog.Scans.Scan(root);

        Assert.Equal(["Old"], Listed(archived: true));
    }
}
