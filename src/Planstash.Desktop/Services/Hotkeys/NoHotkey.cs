using Avalonia.Controls;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.Hotkeys;

/// <summary>For platforms without a supported system-wide shortcut.</summary>
internal sealed class NoHotkey : IGlobalHotkey
{
    public bool Register(Window window, Action pressed) => false;

    public void Dispose()
    {
    }
}
