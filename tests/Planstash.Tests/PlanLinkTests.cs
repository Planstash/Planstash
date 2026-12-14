using System.Threading.Channels;
using Planstash.Desktop.Services;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class PlanLinkTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-link-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Theory]
    [InlineData("planstash://plan/PL-1", "PL-1")]
    [InlineData("planstash://plan/PL-4096", "PL-4096")]
    [InlineData("planstash://plan/PL-999999999999999999", "PL-999999999999999999")]
    public void ReadsThePlanFromALink(string link, string expected)
    {
        Assert.True(PlanLink.TryParse(link, out var id));
        Assert.Equal(expected, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("PL-1")]
    [InlineData("planstash://plan/PL-")]
    [InlineData("planstash://plan/PL-0")]
    [InlineData("planstash://plan/PL-01")]
    [InlineData("planstash://plan/PL--1")]
    [InlineData("planstash://plan/PL-1234567890123456789")]
    [InlineData("planstash://plan/PL-\u0661")]
    [InlineData("planstash://plan/pl-1")]
    [InlineData("PLANSTASH://plan/PL-1")]
    [InlineData("planstash://PLAN/PL-1")]
    [InlineData("planstash:plan/PL-1")]
    [InlineData("planstash:///plan/PL-1")]
    [InlineData("planstash://plan/PL-1/")]
    [InlineData("planstash://plan/PL-1/../PL-2")]
    [InlineData("planstash://plan/PL-1?status=closed")]
    [InlineData("planstash://plan/PL-1#x")]
    [InlineData("planstash://plan/PL-%31")]
    [InlineData("planstash://user@plan/PL-1")]
    [InlineData("planstash://plan:80/PL-1")]
    [InlineData("planstash://repo/PL-1")]
    [InlineData(" planstash://plan/PL-1")]
    [InlineData("planstash://plan/PL-1 ")]
    [InlineData("planstash://plan/PL-1\n")]
    [InlineData("planstash://plan/PL-1\" --hidden")]
    [InlineData("https://plan/PL-1")]
    public void RefusesAnythingElse(string? link)
    {
        Assert.False(PlanLink.TryParse(link, out var id));
        Assert.Null(id);
    }

    [Fact]
    public async Task ALaterStartHandsItsLinkToTheRunningApp()
    {
        var database = Path.Combine(_temp, "planstash.db");
        var asked = Channel.CreateUnbounded<string?>();
        using var first = SingleInstance.Acquire(database)!;
        first.Listen(id => asked.Writer.TryWrite(id));
        await Task.Delay(200);

        async Task<string?> StartAgain(string? link)
        {
            Assert.Null(SingleInstance.Acquire(database, link));
            var id = await asked.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            await Task.Delay(200);
            return id;
        }

        Assert.Equal("PL-7", await StartAgain("planstash://plan/PL-7"));
        Assert.Null(await StartAgain("planstash://plan/PL-7/extra"));
        Assert.Null(await StartAgain(null));
    }

    [Fact]
    public void RevealingAPlanThatIsNotThereSaysSo()
    {
        using var catalog = new TestCatalog(Path.Combine(_temp, "planstash.db"));
        var plan = catalog.Plans.SavePlan("Shared", "x");
        var model = new MainViewModel(
            catalog.Plans, catalog.Repositories, catalog.Accesses, catalog.Scans, catalog.Claims, catalog.Relations, catalog.Commits, catalog.Questions);

        model.Reveal(plan.Id);
        Assert.Equal(plan.Id, model.Selected?.Id);

        model.Reveal("PL-999");
        Assert.Null(model.Selected);
        Assert.Contains("PL-999", model.Message);
    }
}
