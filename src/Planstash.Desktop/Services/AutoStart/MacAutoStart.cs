using System.Security;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.AutoStart;

/// <summary>A LaunchAgent, which unlike a login item can pass an argument.</summary>
public sealed class MacAutoStart(string agentPath, string executable) : IAutoStart
{
    public bool IsSupported =>
        executable.Contains(".app/Contents/MacOS/", StringComparison.Ordinal)
        && !executable.StartsWith("/Volumes/", StringComparison.Ordinal)
        && !executable.Contains("/AppTranslocation/", StringComparison.Ordinal);

    public bool IsEnabled => File.Exists(agentPath);

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            File.Delete(agentPath);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(agentPath)!);
        File.WriteAllText(agentPath, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key><string>app.planstash.desktop</string>
              <key>ProgramArguments</key>
              <array>
                <string>{SecurityElement.Escape(executable)}</string>
                <string>{IAutoStart.HiddenArgument}</string>
              </array>
              <key>RunAtLoad</key><true/>
              <key>ProcessType</key><string>Interactive</string>
              <key>AssociatedBundleIdentifiers</key><string>app.planstash.desktop</string>
            </dict>
            </plist>
            """);
    }
}
