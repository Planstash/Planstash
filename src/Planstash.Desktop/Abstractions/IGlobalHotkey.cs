using Avalonia.Controls;
using Avalonia.Input;

namespace Planstash.Desktop.Abstractions;

public interface IGlobalHotkey : IDisposable
{
    bool IsSupported { get; }

    void Attach(Window window);

    bool Register(KeyGesture gesture, Action pressed);
}
