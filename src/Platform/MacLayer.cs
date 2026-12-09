using System;
using System.Runtime.InteropServices;

namespace ChristmasTree
{
    /// <summary>
    /// macOS: put the tree's NSWindow just above the desktop icons (below every normal window),
    /// show it on all Spaces, and keep it in place during Mission Control / Show Desktop.
    /// </summary>
    static class MacLayer
    {
        const string ObjC = "/usr/lib/libobjc.A.dylib";
        const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

        [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr receiver, IntPtr selector);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendLong(IntPtr receiver, IntPtr selector, long arg);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendULong(IntPtr receiver, IntPtr selector, ulong arg);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendBool(IntPtr receiver, IntPtr selector, bool arg);
        [DllImport(CoreGraphics)] static extern int CGWindowLevelForKey(int key);

        const int kCGNormalWindowLevelKey = 4, kCGFloatingWindowLevelKey = 5, kCGDesktopIconWindowLevelKey = 18;
        const ulong CanJoinAllSpaces = 1 << 0, Stationary = 1 << 4, IgnoresCycle = 1 << 6;

        /// <summary>Accepts either an NSWindow or an NSView handle.</summary>
        public static IntPtr ToNSWindow(IntPtr handle, string descriptor)
        {
            if (descriptor == "NSView") return Send(handle, sel_registerName("window"));
            return handle;
        }

        public static void SetLayer(IntPtr nsWindow, bool topmost)
        {
            if (nsWindow == IntPtr.Zero) return;
            try
            {
                int level = topmost ? CGWindowLevelForKey(kCGFloatingWindowLevelKey) : CGWindowLevelForKey(kCGDesktopIconWindowLevelKey) + 1;
                SendLong(nsWindow, sel_registerName("setLevel:"), level);
                SendULong(nsWindow, sel_registerName("setCollectionBehavior:"), CanJoinAllSpaces | Stationary | IgnoresCycle);
                SendBool(nsWindow, sel_registerName("setHasShadow:"), false);
                Log.W("macOS window level -> " + level + (topmost ? " (floating)" : " (desktop)"));
            }
            catch (Exception ex) { Log.W("macOS layer setup failed: " + ex.Message); }
        }
    }
}
