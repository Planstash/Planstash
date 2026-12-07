using Avalonia.Controls;
using Avalonia.Input;

namespace Planstash.Desktop.Abstractions;

/// <summary>One system-wide shortcut.</summary>
public interface IGlobalHotkey : IDisposable
{
    bool IsSupported { get; }

    /// <summary>The window that receives the key messages, where the platform needs one.</summary>
    void Attach(Window window);

    /// <summary>
    /// Replaces the registered shortcut. False when the system refuses, for example because another app has it.
    /// </summary>
    bool Register(KeyGesture gesture, Action pressed);
}
