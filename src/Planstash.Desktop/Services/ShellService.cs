using System.Diagnostics;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services;

public sealed class ShellService : IShellService
{
    public void OpenFile(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    public void OpenUrl(Uri url)
    {
        if (url.Scheme != Uri.UriSchemeHttps) throw new ArgumentException("Only https addresses are opened.", nameof(url));
        Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }

    public void RevealFile(string path)
    {
        var start = OperatingSystem.IsMacOS() ? new ProcessStartInfo("open", ["-R", path])
            : OperatingSystem.IsWindows() ? new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            : new ProcessStartInfo("xdg-open", [Path.GetDirectoryName(path)!]);
        Process.Start(start)?.Dispose();
    }
}
