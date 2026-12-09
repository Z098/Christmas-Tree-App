using System;
using System.Runtime.InteropServices;

namespace ChristmasTree
{
    /// <summary>
    /// Linux (X11, including XWayland): ask the window manager to keep the tree below other windows,
    /// on every workspace, and out of the taskbar and pager (EWMH _NET_WM_STATE hints).
    /// </summary>
    static class X11Layer
    {
        const string LibX11 = "libX11.so.6";
        static IntPtr display;

        [DllImport(LibX11)] static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport(LibX11)] static extern IntPtr XDefaultRootWindow(IntPtr display);
        [DllImport(LibX11)] static extern IntPtr XInternAtom(IntPtr display, string name, bool onlyIfExists);
        [DllImport(LibX11)] static extern int XSendEvent(IntPtr display, IntPtr window, bool propagate, IntPtr mask, ref XClientMessageEvent ev);
        [DllImport(LibX11)] static extern int XFlush(IntPtr display);

        // XClientMessageEvent padded to sizeof(XEvent) (24 longs) on 64-bit.
        [StructLayout(LayoutKind.Explicit, Size = 192)]
        struct XClientMessageEvent
        {
            [FieldOffset(0)] public int type;
            [FieldOffset(8)] public IntPtr serial;
            [FieldOffset(16)] public int send_event;
            [FieldOffset(24)] public IntPtr display;
            [FieldOffset(32)] public IntPtr window;
            [FieldOffset(40)] public IntPtr message_type;
            [FieldOffset(48)] public int format;
            [FieldOffset(56)] public IntPtr l0;
            [FieldOffset(64)] public IntPtr l1;
            [FieldOffset(72)] public IntPtr l2;
            [FieldOffset(80)] public IntPtr l3;
            [FieldOffset(88)] public IntPtr l4;
        }

        const int ClientMessage = 33;
        const long SubstructureNotifyMask = 1L << 19, SubstructureRedirectMask = 1L << 20;
        const int Remove = 0, Add = 1;

        static void State(IntPtr window, int action, string atom1, string atom2 = null)
        {
            var ev = new XClientMessageEvent
            {
                type = ClientMessage,
                send_event = 1,
                display = display,
                window = window,
                message_type = XInternAtom(display, "_NET_WM_STATE", false),
                format = 32,
                l0 = new IntPtr(action),
                l1 = XInternAtom(display, atom1, false),
                l2 = atom2 == null ? IntPtr.Zero : XInternAtom(display, atom2, false),
                l3 = new IntPtr(1), // source: normal application
            };
            XSendEvent(display, XDefaultRootWindow(display), false, new IntPtr(SubstructureRedirectMask | SubstructureNotifyMask), ref ev);
        }

        public static void SetLayer(IntPtr xid, bool topmost)
        {
            if (xid == IntPtr.Zero) return;
            try
            {
                if (display == IntPtr.Zero) display = XOpenDisplay(IntPtr.Zero);
                if (display == IntPtr.Zero) { Log.W("X11: no display"); return; }
                State(xid, Add, "_NET_WM_STATE_STICKY");
                State(xid, Add, "_NET_WM_STATE_SKIP_TASKBAR", "_NET_WM_STATE_SKIP_PAGER");
                if (topmost)
                {
                    State(xid, Remove, "_NET_WM_STATE_BELOW");
                    State(xid, Add, "_NET_WM_STATE_ABOVE");
                }
                else
                {
                    State(xid, Remove, "_NET_WM_STATE_ABOVE");
                    State(xid, Add, "_NET_WM_STATE_BELOW");
                }
                XFlush(display);
                Log.W("X11 window state -> " + (topmost ? "above" : "below") + ", sticky, skip taskbar");
            }
            catch (Exception ex) { Log.W("X11 layer setup failed: " + ex.Message); }
        }
    }
}
