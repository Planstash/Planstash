using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.Hotkeys;

[SupportedOSPlatform("windows")]
internal sealed partial class WindowsHotkey : IGlobalHotkey
{
    private const int Id = 0x504C;
    private const uint HotKeyMessage = 0x0312;

    private IntPtr _window;
    private Action? _pressed;
    private bool _hooked;
    private bool _registered;

    public bool IsSupported => true;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(IntPtr window, int id);

    public void Attach(Window window)
    {
        if (window.TryGetPlatformHandle()?.Handle is not { } handle) return;
        _window = handle;
        if (_hooked) return;
        Win32Properties.AddWndProcHookCallback(window, (IntPtr _, uint message, IntPtr w, IntPtr _, ref bool handled) =>
        {
            if (message == HotKeyMessage && w == Id && _pressed is { } pressed)
            {
                Dispatcher.UIThread.Post(pressed);
                handled = true;
            }
            return IntPtr.Zero;
        });
        _hooked = true;
    }

    public bool Register(KeyGesture gesture, Action pressed)
    {
        Dispose();
        if (_window == IntPtr.Zero || VirtualKey(gesture.Key) is not { } key) return false;
        _pressed = pressed;
        var modifiers = (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 0x0001u : 0)
            | (gesture.KeyModifiers.HasFlag(KeyModifiers.Control) ? 0x0002u : 0)
            | (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0x0004u : 0)
            | (gesture.KeyModifiers.HasFlag(KeyModifiers.Meta) ? 0x0008u : 0);
        return _registered = RegisterHotKey(_window, Id, modifiers, key);
    }

    private static uint? VirtualKey(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (uint)('A' + (key - Key.A)),
        >= Key.D0 and <= Key.D9 => (uint)('0' + (key - Key.D0)),
        >= Key.F1 and <= Key.F12 => (uint)(0x70 + (key - Key.F1)),
        Key.Space => 0x20,
        _ => null,
    };

    public void Dispose()
    {
        if (_registered) UnregisterHotKey(_window, Id);
        _registered = false;
    }
}
