using Planstash.Desktop.Formatting;

namespace Planstash.Tests;

public sealed class ErrorReportTests
{
    [Fact]
    public void TheHomeFolderIsHiddenAndALongReportStillFitsAnAddress()
    {
        var report = new ErrorReport(
            new IOException("/Users/someone/code/app/PLAN.md " + new string('ş', 20_000)), home: "/Users/someone");

        Assert.Contains("~/code/app/PLAN.md", report.Text);
        Assert.DoesNotContain("someone", report.Text);
        var url = report.IssueUrl().AbsoluteUri;
        Assert.StartsWith("https://github.com/Planstash/Planstash/issues/new?", url);
        Assert.InRange(url.Length, 1, 7000);
    }
}
