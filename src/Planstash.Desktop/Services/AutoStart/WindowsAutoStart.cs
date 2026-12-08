using System.Runtime.Versioning;
using Microsoft.Win32;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.AutoStart;

[SupportedOSPlatform("windows")]
public sealed class WindowsAutoStart(string executable) : IAutoStart
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Planstash";

    public bool IsSupported => Path.GetFileName(executable).Equals("PlanstashDesktop.exe", StringComparison.OrdinalIgnoreCase);

    public bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Run);
            return key?.GetValue(Name) is not null;
        }
    }

    public void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        if (enabled) key.SetValue(Name, $"\"{executable}\" {IAutoStart.HiddenArgument}");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
