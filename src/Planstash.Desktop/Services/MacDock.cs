using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Planstash.Desktop.Services;

/// <summary>Shows or removes the Dock icon. A hidden window alone leaves the app in the Dock.</summary>
[SupportedOSPlatform("macos")]
internal static partial class MacDock
{
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    private const nint Regular = 0;
    private const nint Accessory = 1;

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjectiveC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr Send(IntPtr receiver, IntPtr selector, nint value);

    public static void SetVisible(bool visible)
    {
        var app = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        Send(app, sel_registerName("setActivationPolicy:"), visible ? Regular : Accessory);
        if (visible) Send(app, sel_registerName("activateIgnoringOtherApps:"), 1);
    }
}
