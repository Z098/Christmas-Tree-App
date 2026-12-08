using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ChristmasTree
{
    /// <summary>Diagnostic log written next to the exe (or to %LOCALAPPDATA% if that folder isn't writable).</summary>
    static class Log
    {
        static readonly object gate = new object();
        public static string FilePath { get; private set; }

        public static void Init()
        {
            string dir = null;
            try
            {
                dir = Path.GetDirectoryName(Application.ExecutablePath);
                string probe = Path.Combine(dir, "ChristmasTree.log");
                using (File.Open(probe, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { }
                FilePath = probe;
            }
            catch
            {
                try
                {
                    dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopChristmasTree");
                    Directory.CreateDirectory(dir);
                    FilePath = Path.Combine(dir, "ChristmasTree.log");
                }
                catch { FilePath = null; }
            }
            try
            {
                if (FilePath != null && File.Exists(FilePath) && new FileInfo(FilePath).Length > 2 * 1024 * 1024)
                    File.Delete(FilePath);
            }
            catch { }
        }

        public static void W(string msg)
        {
            if (FilePath == null) return;
            try
            {
                lock (gate)
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + msg + "\r\n");
            }
            catch { }
        }

        public static void Open()
        {
            try { if (FilePath != null) Process.Start(FilePath); } catch (Exception ex) { W("Open log failed: " + ex.Message); }
        }

        // ---- helpers for describing windows ----
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

        public static string Describe(IntPtr h)
        {
            if (h == IntPtr.Zero) return "(none)";
            var t = new StringBuilder(256); var c = new StringBuilder(256);
            GetWindowText(h, t, 256); GetClassName(h, c, 256);
            return string.Format("0x{0:X} [{1}] \"{2}\"", h.ToInt64(), c, t);
        }

        public static IntPtr TopWindowAt(int x, int y)
        {
            IntPtr h = WindowFromPoint(new POINT { X = x, Y = y });
            return h == IntPtr.Zero ? h : GetAncestor(h, 2 /* GA_ROOT */);
        }

        public static string Styles(IntPtr h)
        {
            return string.Format("style=0x{0:X8} exstyle=0x{1:X8}", GetWindowLong(h, -16), GetWindowLong(h, -20));
        }

        public static string Rect(IntPtr h)
        {
            RECT r; GetWindowRect(h, out r);
            return string.Format("rect=({0},{1})-({2},{3})", r.L, r.T, r.R, r.B);
        }

        /// <summary>Short stack of who called, for show/hide events.</summary>
        public static string Caller()
        {
            var st = new StackTrace(2, false);
            var sb = new StringBuilder();
            for (int i = 0; i < Math.Min(6, st.FrameCount); i++)
            {
                var m = st.GetFrame(i).GetMethod();
                if (m == null) continue;
                if (sb.Length > 0) sb.Append(" <- ");
                sb.Append(m.DeclaringType != null ? m.DeclaringType.Name + "." : "").Append(m.Name);
            }
            return sb.ToString();
        }
    }
}
