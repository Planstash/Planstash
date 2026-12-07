using Avalonia.Controls;

namespace Planstash.Desktop.Abstractions;

/// <summary>A system-wide shortcut: Control+Option+N on macOS, Ctrl+Alt+N on Windows.</summary>
public interface IGlobalHotkey : IDisposable
{
    /// <summary>False when the system refuses, for example because another app has the shortcut.</summary>
    bool Register(Window window, Action pressed);
}
