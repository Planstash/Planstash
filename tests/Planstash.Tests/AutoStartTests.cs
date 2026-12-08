using Planstash.Desktop.Services;
using Planstash.Desktop.Services.AutoStart;
using Planstash.Desktop.ViewModels;

namespace Planstash.Tests;

public sealed class AutoStartTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("planstash-start-").FullName;

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    [Fact]
    public void TheCheckBoxWritesAndRemovesTheAgentThatStartsHidden()
    {
        var agent = Path.Combine(_temp, "LaunchAgents", "planstash.plist");
        var model = new AutoStartViewModel(new MacAutoStart(agent, "/Applications/A & B.app/Contents/MacOS/PlanstashDesktop"));
        model.Refresh();
        Assert.True(model.IsSupported);
        Assert.False(model.IsEnabled);

        model.IsEnabled = true;
        var text = File.ReadAllText(agent);
        Assert.Contains("<string>/Applications/A &amp; B.app/Contents/MacOS/PlanstashDesktop</string>", text);
        Assert.Contains("<string>--hidden</string>", text);

        model.IsEnabled = false;
        Assert.False(File.Exists(agent));
    }

    [Theory]
    [InlineData("/Volumes/Planstash/Planstash.app/Contents/MacOS/PlanstashDesktop")]
    [InlineData("/Users/x/code/bin/Debug/PlanstashDesktop")]
    public void ACopyWithoutAStablePlaceCannotStartAtLogin(string executable) =>
        Assert.False(new MacAutoStart(Path.Combine(_temp, "a.plist"), executable).IsSupported);

    [Fact]
    public async Task StartingAgainAsksTheRunningAppToShowItself()
    {
        var database = Path.Combine(_temp, "planstash.db");
        var asked = new TaskCompletionSource();
        using (var first = SingleInstance.Acquire(database)!)
        {
            first.Listen(() => asked.TrySetResult());
            await Task.Delay(200);

            Assert.Null(SingleInstance.Acquire(database));
            await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        using var next = SingleInstance.Acquire(database);
        Assert.NotNull(next);
    }
}
