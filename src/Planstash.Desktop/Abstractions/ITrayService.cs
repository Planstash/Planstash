using Avalonia.Controls;

namespace Planstash.Desktop.Abstractions;

/// <summary>The menu bar (macOS) or notification area (Windows) icon the window hides behind.</summary>
public interface ITrayService : IDisposable
{
    /// <summary>From now on, minimizing or closing <paramref name="window"/> hides it behind the icon.</summary>
    void Attach(Window window, Action quit, Action quickNote);

    void Restore();

    void Notify(string title, string body);
}
