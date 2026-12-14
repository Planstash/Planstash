using System.Diagnostics;

namespace Planstash.Desktop.Services;

/// <summary>
/// A notification shown with what the system already has. The text is handed over as data, never as part of
/// a script, because plan titles come from files and agents.
/// </summary>
public static class DesktopNotification
{
    private const string WindowsScript = """
        [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] > $null
        $xml = [Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent('ToastText02')
        $text = $xml.GetElementsByTagName('text')
        $text.Item(0).AppendChild($xml.CreateTextNode($env:PLANSTASH_TITLE)) > $null
        $text.Item(1).AppendChild($xml.CreateTextNode($env:PLANSTASH_BODY)) > $null
        $app = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'
        [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($app).Show([Windows.UI.Notifications.ToastNotification]::new($xml))
        """;

    public static ProcessStartInfo Mac(string title, string body) => new("/usr/bin/osascript",
    [
        "-e", "on run argv",
        "-e", "display notification (item 2 of argv) with title (item 1 of argv)",
        "-e", "end run",
        "--", title, body,
    ]);

    public static ProcessStartInfo Windows(string title, string body)
    {
        var start = new ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-Command", WindowsScript])
        {
            CreateNoWindow = true,
        };
        start.Environment["PLANSTASH_TITLE"] = title;
        start.Environment["PLANSTASH_BODY"] = body;
        return start;
    }
}
