using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class WatcherTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-watch-").FullName;

    public void Dispose()
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            try
            {
                Directory.Delete(_temp, recursive: true);
                return;
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The change did not reach the catalog.");
            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task AddingEditingAndDeletingAFileReachesTheCatalog()
    {
        var root = Path.Combine(_temp, "notes");
        Directory.CreateDirectory(root);
        using var catalog = new TestCatalog(Path.Combine(_temp, "db", "planstash.db"));
        catalog.Scans.Scan(root);
        using var watcher = catalog.CreateWatcher();
        watcher.Sync();
        var plan = Path.Combine(root, "PLAN.md");

        File.WriteAllText(plan, "# First");
        await Eventually(() => catalog.Plans.AllPlans() is [{ Title: "First" }]);

        // Editors often write a temporary file and move it over the original.
        File.WriteAllText(plan + ".tmp", "# Second");
        File.Move(plan + ".tmp", plan, overwrite: true);
        await Eventually(() => catalog.Plans.AllPlans() is [{ Title: "Second", Id: "PL-1" }]);

        File.Delete(plan);
        await Eventually(() => catalog.Plans.AllPlans() is [{ Availability: Availability.Missing }]);
    }

    [Fact]
    public async Task ChangesThatKeepComingDoNotPostponeTheScan()
    {
        var root = Path.Combine(_temp, "busy");
        Directory.CreateDirectory(root);
        using var catalog = new TestCatalog(Path.Combine(_temp, "db", "planstash.db"));
        catalog.Scans.Scan(root);
        using var watcher = catalog.CreateWatcher();
        var scanned = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        watcher.Scanned += _ => scanned.TrySetResult();
        watcher.Sync();

        var deadline = DateTime.UtcNow.AddSeconds(10);
        for (var i = 0; !scanned.Task.IsCompleted && DateTime.UtcNow < deadline; i++)
        {
            File.WriteAllText(Path.Combine(root, $"note-{i % 5}.md"), $"# {i}");
            await Task.Delay(150);
        }

        Assert.True(scanned.Task.IsCompleted, "No scan while files kept changing.");
    }
}
