using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Planstash.Desktop.Abstractions;

namespace Planstash.Desktop.Services.Hotkeys;

/// <summary>Uses Carbon's hot key API, which needs no accessibility permission.</summary>
internal sealed partial class MacHotkey : IGlobalHotkey
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const uint KeyboardClass = 0x6B657962; // 'keyb'
    private const uint HotKeyPressed = 5;
    private const uint ControlAndOption = 0x1000 | 0x0800;
    private const uint KeyN = 45;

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

    public bool Register(Window window, Action pressed)
    {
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
        var id = new HotKeyId { Signature = 0x504C5354, Id = 1 };
        return RegisterEventHotKey(KeyN, ControlAndOption, id, target, 0, out _hotKey) == 0;
    }

    public void Dispose()
    {
        if (_hotKey != IntPtr.Zero) _ = UnregisterEventHotKey(_hotKey);
        if (_handler != IntPtr.Zero) _ = RemoveEventHandler(_handler);
        _hotKey = _handler = IntPtr.Zero;
    }
}
