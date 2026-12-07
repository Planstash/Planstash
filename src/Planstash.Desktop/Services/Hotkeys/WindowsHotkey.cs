using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Threading;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.Hotkeys;

[SupportedOSPlatform("windows")]
internal sealed partial class WindowsHotkey : IGlobalHotkey
{
    private const int Id = 0x504C;
    private const uint Alt = 0x0001;
    private const uint Control = 0x0002;
    private const uint HotKeyMessage = 0x0312;

    private IntPtr _window;
    private Action? _pressed;
    private bool _hooked;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr window, int id);

    public bool Register(Window window, Action pressed)
    {
        if (window.TryGetPlatformHandle()?.Handle is not { } handle) return false;
        _pressed = pressed;
        if (!_hooked)
        {
            Win32Properties.AddWndProcHookCallback(window, (IntPtr _, uint message, IntPtr w, IntPtr _, ref bool handled) =>
            {
                if (message == HotKeyMessage && w == Id)
                {
                    Dispatcher.UIThread.Post(_pressed);
                    handled = true;
                }
                return IntPtr.Zero;
            });
            _hooked = true;
        }
        _window = handle;
        return RegisterHotKey(handle, Id, Control | Alt, 'N');
    }

    public void Dispose()
    {
        if (_window != IntPtr.Zero) UnregisterHotKey(_window, Id);
        _window = IntPtr.Zero;
    }
}
