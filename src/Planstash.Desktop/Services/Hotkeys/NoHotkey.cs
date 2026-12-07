using Avalonia.Controls;
using Avalonia.Input;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.Hotkeys;

/// <summary>For platforms without a supported system-wide shortcut.</summary>
internal sealed class NoHotkey : IGlobalHotkey
{
    public bool IsSupported => false;

    public void Attach(Window window)
    {
    }

    public bool Register(KeyGesture gesture, Action pressed) => false;

    public void Dispose()
    {
    }
}
