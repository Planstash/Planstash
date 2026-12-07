using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.Hotkeys;

/// <summary>Uses Carbon's hot key API, which needs no accessibility permission.</summary>
internal sealed partial class MacHotkey : IGlobalHotkey
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const uint KeyboardClass = 0x6B657962; // 'keyb'
    private const uint HotKeyPressed = 5;

    private IntPtr _handler;
    private IntPtr _hotKey;
    private EventHandler? _callback;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EventHandler(IntPtr next, IntPtr @event, IntPtr userData);

    [StructLayout(LayoutKind.Sequential)]
    private struct EventType
    {
        public uint Class;
        public uint Kind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HotKeyId
    {
        public uint Signature;
        public uint Id;
    }

    [LibraryImport(Carbon)]
    private static partial IntPtr GetApplicationEventTarget();

    [LibraryImport(Carbon)]
    private static partial int InstallEventHandler(
        IntPtr target, IntPtr handler, nuint count, in EventType types, IntPtr userData, out IntPtr reference);

    [LibraryImport(Carbon)]
    private static partial int RegisterEventHotKey(
        uint keyCode, uint modifiers, HotKeyId id, IntPtr target, uint options, out IntPtr reference);

    [LibraryImport(Carbon)]
    private static partial int UnregisterEventHotKey(IntPtr reference);

    [LibraryImport(Carbon)]
    private static partial int RemoveEventHandler(IntPtr reference);

    public bool IsSupported => true;

    public void Attach(Window window)
    {
    }

    public bool Register(KeyGesture gesture, Action pressed)
    {
        Dispose();
        if (KeyCode(gesture.Key) is not { } key) return false;
        // The delegate is kept in a field: native code calls it for as long as it is registered.
        _callback = (_, _, _) =>
        {
            Dispatcher.UIThread.Post(pressed);
            return 0;
        };
        var target = GetApplicationEventTarget();
        var type = new EventType { Class = KeyboardClass, Kind = HotKeyPressed };
        if (InstallEventHandler(target, Marshal.GetFunctionPointerForDelegate(_callback), 1, in type, IntPtr.Zero, out _handler) != 0)
            return false;
        var modifiers = (gesture.KeyModifiers.HasFlag(KeyModifiers.Meta) ? 0x0100u : 0)
            | (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0x0200u : 0)
            | (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt) ? 0x0800u : 0)
            | (gesture.KeyModifiers.HasFlag(KeyModifiers.Control) ? 0x1000u : 0);
        var id = new HotKeyId { Signature = 0x504C5354, Id = 1 };
        return RegisterEventHotKey(key, modifiers, id, target, 0, out _hotKey) == 0;
    }

    // Virtual key codes name positions on the keyboard, as laid out on a US keyboard.
    private static uint? KeyCode(Key key)
    {
        ReadOnlySpan<byte> letters = [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6];
        ReadOnlySpan<byte> digits = [29, 18, 19, 20, 21, 23, 22, 26, 28, 25];
        ReadOnlySpan<byte> functions = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111];
        return key switch
        {
            >= Key.A and <= Key.Z => letters[key - Key.A],
            >= Key.D0 and <= Key.D9 => digits[key - Key.D0],
            >= Key.F1 and <= Key.F12 => functions[key - Key.F1],
            Key.Space => 49,
            _ => null,
        };
    }

    public void Dispose()
    {
        if (_hotKey != IntPtr.Zero) _ = UnregisterEventHotKey(_hotKey);
        if (_handler != IntPtr.Zero) _ = RemoveEventHandler(_handler);
        _hotKey = _handler = IntPtr.Zero;
    }
}
