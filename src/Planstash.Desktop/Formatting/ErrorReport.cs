using System.Runtime.InteropServices;
using Planstash.Core.Configuration;

namespace Planstash.Desktop.Formatting;

public sealed class ErrorReport
{
    private const string NewIssue = "https://github.com/Planstash/Planstash/issues/new";

    private const int MaxUrlLength = 7000;

    private readonly string _title;

    public ErrorReport(Exception error, string? home = null)
    {
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string Hide(string value) => home.Length > 1 ? value.Replace(home, "~", StringComparison.OrdinalIgnoreCase) : value;

        _title = $"Crash: {error.GetType().Name}";
        Text = $"{PlanstashVersion.Line}\n{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})\n\n{Hide(error.ToString())}";
    }

    public string Text { get; }

    public Uri IssueUrl()
    {
        var length = Text.Length;
        while (true)
        {
            var body = $"**What were you doing?**\n\n\n**Error**\n\n```text\n{Text[..length]}\n```\n";
            var url = $"{NewIssue}?labels=bug&title={Uri.EscapeDataString(_title)}&body={Uri.EscapeDataString(body)}";
            if (url.Length <= MaxUrlLength) return new Uri(url);
            length = length * 9 / 10;
            if (length > 0 && char.IsHighSurrogate(Text[length - 1])) length--;
        }
    }
}
