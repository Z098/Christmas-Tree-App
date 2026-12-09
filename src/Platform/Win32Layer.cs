using System;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace ChristmasTree
{
    /// <summary>
    /// Windows: the tree window is a per-pixel-alpha layered window (UpdateLayeredWindow), so only the tree
    /// is visible and clicks pass straight through the transparent parts. It is "owned" by the shell's
    /// desktop window, which keeps it just above the wallpaper and below normal windows, and it never
    /// activates, so clicking it doesn't lift it in front of programs.
    /// </summary>
    sealed class Win32Layer : IPresenter
    {
        readonly IntPtr hwnd;
        IntPtr memDC, hBitmap, oldBitmap, bits;
        SKSurface surface;
        int w, h;
        IntPtr desktopOwner;
        WndProcDelegate proc;   // kept alive for as long as the window
        IntPtr oldProc;
        public int UlwFailures, LastUlwError;

        public Win32Layer(IntPtr hwnd)
        {
            this.hwnd = hwnd;
            EnsureStyles();
            // Subclass the window so clicks never activate it.
            proc = WndProc;
            oldProc = SetWindowLongPtr(hwnd, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(proc));
            Log.W("Win32 layered window set up, hwnd=0x" + hwnd.ToInt64().ToString("X"));
        }

        IntPtr WndProc(IntPtr h, uint msg, IntPtr wp, IntPtr lp)
        {
            if (msg == WM_MOUSEACTIVATE) return (IntPtr)MA_NOACTIVATE;
            return CallWindowProc(oldProc, h, msg, wp, lp);
        }

        /// <summary>Avalonia may rewrite the extended style when it updates window properties; put our bits back.</summary>
        void EnsureStyles()
        {
            long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            long want = ex | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            want &= ~WS_EX_APPWINDOW;
            if (want != ex) SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(want));
        }

        // ---------- desktop layer ----------
        static IntPtr FindDesktopWindow()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                return progman;
            IntPtr w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero)
                if (FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return w;
            return progman;
        }

        public bool OwnerLost { get { return desktopOwner == IntPtr.Zero || !IsWindow(desktopOwner); } }

        public void SetLayer(bool topmost)
        {
            if (topmost)
            {
                SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                return;
            }
            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            IntPtr owner = FindDesktopWindow();
            if (owner != desktopOwner || GetWindow(hwnd, GW_OWNER) != owner)
            {
                SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, owner);
                desktopOwner = owner;
                Log.W("Attached to desktop window 0x" + owner.ToInt64().ToString("X"));
            }
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        // ---------- presenting ----------
        public void Resize(int width, int height)
        {
            if (width == w && height == h && surface != null) return;
            Free();
            w = Math.Max(1, width); h = Math.Max(1, height);
            IntPtr screen = GetDC(IntPtr.Zero);
            memDC = CreateCompatibleDC(screen);
            ReleaseDC(IntPtr.Zero, screen);
            var bi = new BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h, // top-down
                biPlanes = 1,
                biBitCount = 32,
            };
            hBitmap = CreateDIBSection(memDC, ref bi, 0, out bits, IntPtr.Zero, 0);
            oldBitmap = SelectObject(memDC, hBitmap);
            surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), bits, w * 4);
        }

        public SKCanvas BeginFrame()
        {
            if (surface == null) return null;
            surface.Canvas.Clear(SKColors.Transparent);
            return surface.Canvas;
        }

        public void EndFrame()
        {
            if (surface == null) return;
            surface.Canvas.Flush();
            EnsureStyles();
            var size = new SIZE { cx = w, cy = h };
            var src = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(hwnd, IntPtr.Zero, IntPtr.Zero, ref size, memDC, ref src, 0, ref blend, ULW_ALPHA))
            {
                LastUlwError = Marshal.GetLastWin32Error();
                if (UlwFailures++ < 5) Log.W("UpdateLayeredWindow FAILED, error=" + LastUlwError + " size=" + w + "x" + h);
            }
        }

        public unsafe int AlphaAt(int x, int y)
        {
            if (bits == IntPtr.Zero || x < 0 || y < 0 || x >= w || y >= h) return 0;
            return ((byte*)bits)[(y * w + x) * 4 + 3];
        }

        void Free()
        {
            surface?.Dispose(); surface = null;
            if (memDC != IntPtr.Zero)
            {
                SelectObject(memDC, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memDC);
                memDC = IntPtr.Zero; bits = IntPtr.Zero;
            }
        }

        public void Dispose() { Free(); }

        // ---------- Win32 ----------
        delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        const int GWL_EXSTYLE = -20, GWLP_WNDPROC = -4, GWLP_HWNDPARENT = -8;
        const long WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_APPWINDOW = 0x40000;
        const uint WM_MOUSEACTIVATE = 0x21;
        const int MA_NOACTIVATE = 3, ULW_ALPHA = 2;
        const uint GW_OWNER = 4;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
        static readonly IntPtr HWND_BOTTOM = new IntPtr(1), HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int idx, IntPtr val);
        [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] static extern IntPtr CallWindowProc(IntPtr prev, IntPtr h, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
    }
}
