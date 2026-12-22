using Planstash.Core.Agents;
using Planstash.Core.Models;

namespace Planstash.Tests;

public sealed class ProcessRunnerTests
{
    private static ProcessResult Capture(string command, int seconds)
    {
        var (program, arguments) = OperatingSystem.IsWindows()
            ? ("cmd.exe", new[] { "/d", "/s", "/c", command })
            : ("/bin/sh", ["-c", command]);
        return new ProcessRunner().Capture(program, arguments, AppContext.BaseDirectory, TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public void AProgramLeftInTheBackgroundDoesNotHoldTheResult()
    {
        var result = Capture(OperatingSystem.IsWindows() ? "echo done& start /b ping -n 20 127.0.0.1" : "echo done; sleep 20 &", 15);

        Assert.Equal(0, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.StartsWith("done", result.Output, StringComparison.Ordinal);
        Assert.True(result.Duration < TimeSpan.FromSeconds(10), result.Duration.ToString());
    }

    [Fact]
    public void AProgramThatReadsItsInputFindsItEmpty()
    {
        var result = Capture("sort", 5);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("", result.Output);
    }

    [Fact]
    public void ALargeOutputIsKeptWhole()
    {
        var result = Capture(OperatingSystem.IsWindows() ? "for /l %i in (1,1,3000) do @echo line %i" : "i=0; while [ $i -lt 3000 ]; do i=$((i+1)); echo line $i; done", 30);

        Assert.Equal(3000, result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void ATimeoutKeepsWhatWasPrinted()
    {
        var result = Capture(OperatingSystem.IsWindows() ? "echo started& ping -n 20 127.0.0.1 >nul" : "echo started; sleep 20", 1);

        Assert.True(result.TimedOut);
        Assert.Null(result.ExitCode);
        Assert.StartsWith("started", result.Output, StringComparison.Ordinal);
    }
}
