using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Planstash.Desktop.Services;

/// <summary>
/// Notifications sent by the app itself, so macOS shows them with its name and icon. They need an app bundle:
/// macOS refuses, by ending the process, a program without a bundle identifier, such as <c>dotnet run</c>.
/// </summary>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacNotifications
{
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";
    private const string Framework = "/System/Library/Frameworks/UserNotifications.framework/UserNotifications";
    private const nuint AuthorizeAlert = 1 << 2;
    private const nuint PresentListAndBanner = (1 << 3) | (1 << 4);
    private const int GlobalBlock = 1 << 28;

    // Waiting for the answer to the permission request, which macOS gives on another thread.
    private static readonly ConcurrentQueue<(string Title, string Body)> Pending = new();
    private static IntPtr _center;
    private static Block* _authorized;
    private static Action? _opened;

    [StructLayout(LayoutKind.Sequential)]
    private struct Block
    {
        public IntPtr Class;
        public int Flags;
        public int Reserved;
        public IntPtr Invoke;
        public BlockDescriptor* Descriptor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
    }

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_allocateClassPair(IntPtr parent, string name, nuint extraBytes);

    [LibraryImport(ObjectiveC)]
    private static partial void objc_registerClassPair(IntPtr type);

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool class_addMethod(IntPtr type, IntPtr selector, IntPtr method, string signature);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr value);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr first, IntPtr second);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr first, IntPtr second, IntPtr third);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr SendText(IntPtr receiver, IntPtr selector, string value);

    /// <summary>False when the app does not run from a bundle. <paramref name="opened"/> runs when a notification is clicked.</summary>
    public static bool TryShow(string title, string body, Action opened)
    {
        if (!Start()) return false;
        _opened = opened;
        Pending.Enqueue((title, body));
        // The first call asks the user; later ones answer at once with what is set in System Settings.
        Send(_center, sel_registerName("requestAuthorizationWithOptions:completionHandler:"), (IntPtr)AuthorizeAlert, (IntPtr)_authorized);
        return true;
    }

    private static bool Start()
    {
        if (_center != IntPtr.Zero) return true;
        var bundle = Send(objc_getClass("NSBundle"), sel_registerName("mainBundle"));
        if (Send(bundle, sel_registerName("bundleIdentifier")) == IntPtr.Zero) return false;
        if (!NativeLibrary.TryLoad(Framework, out _)) return false;

        // Both live as long as the app: the center does not keep its delegate alive.
        _authorized = CreateBlock((IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, byte, IntPtr, void>)&OnAuthorized);
        var center = Send(objc_getClass("UNUserNotificationCenter"), sel_registerName("currentNotificationCenter"));
        Send(center, sel_registerName("setDelegate:"), CreateDelegate());
        _center = center;
        return true;
    }

    private static Block* CreateBlock(IntPtr invoke)
    {
        var descriptor = (BlockDescriptor*)NativeMemory.AllocZeroed((nuint)sizeof(BlockDescriptor));
        descriptor->Size = (nuint)sizeof(Block);
        var block = (Block*)NativeMemory.AllocZeroed((nuint)sizeof(Block));
        block->Class = NativeLibrary.GetExport(NativeLibrary.Load(LibSystem), "_NSConcreteGlobalBlock");
        block->Flags = GlobalBlock;
        block->Invoke = invoke;
        block->Descriptor = descriptor;
        return block;
    }

    private static IntPtr CreateDelegate()
    {
        var type = objc_allocateClassPair(objc_getClass("NSObject"), "PlanstashNotificationDelegate", 0);
        class_addMethod(type, sel_registerName("userNotificationCenter:willPresentNotification:withCompletionHandler:"),
            (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, Block*, void>)&OnPresent, "v@:@@@?");
        class_addMethod(type, sel_registerName("userNotificationCenter:didReceiveNotificationResponse:withCompletionHandler:"),
            (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, Block*, void>)&OnOpened, "v@:@@@?");
        objc_registerClassPair(type);
        return Send(type, sel_registerName("new"));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAuthorized(IntPtr block, byte granted, IntPtr error)
    {
        while (Pending.TryDequeue(out var notice))
            if (granted != 0) Add(notice.Title, notice.Body);
    }

    private static void Add(string title, string body)
    {
        var content = Send(objc_getClass("UNMutableNotificationContent"), sel_registerName("new"));
        Send(content, sel_registerName("setTitle:"), Text(title));
        Send(content, sel_registerName("setBody:"), Text(body));
        var request = Send(objc_getClass("UNNotificationRequest"), sel_registerName("requestWithIdentifier:content:trigger:"),
            Text(Guid.NewGuid().ToString()), content, IntPtr.Zero);
        Send(_center, sel_registerName("addNotificationRequest:withCompletionHandler:"), request, IntPtr.Zero);
        Send(content, sel_registerName("release"));
    }

    private static IntPtr Text(string value) => SendText(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), value);

    /// <summary>Without this, macOS shows nothing while the app is in front.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnPresent(IntPtr self, IntPtr selector, IntPtr center, IntPtr notification, Block* completion) =>
        ((delegate* unmanaged[Cdecl]<Block*, nuint, void>)completion->Invoke)(completion, PresentListAndBanner);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnOpened(IntPtr self, IntPtr selector, IntPtr center, IntPtr response, Block* completion)
    {
        _opened?.Invoke();
        ((delegate* unmanaged[Cdecl]<Block*, void>)completion->Invoke)(completion);
    }
}
