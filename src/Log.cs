using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace ChristmasTree
{
    /// <summary>
    /// Diagnostic log. On Windows it's written next to the exe when that folder is writable,
    /// otherwise (and on macOS/Linux) in the app's settings folder.
    /// </summary>
    static class Log
    {
        static readonly object gate = new object();
        public static string FilePath { get; private set; }

        public static void Init()
        {
            FilePath = null;
            if (OperatingSystem.IsWindows())
            {
                try
                {
                    string probe = Path.Combine(AppContext.BaseDirectory, "ChristmasTree.log");
                    using (File.Open(probe, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { }
                    FilePath = probe;
                }
                catch { }
            }
            if (FilePath == null)
            {
                try { FilePath = Path.Combine(Settings.Folder, "ChristmasTree.log"); }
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
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }

        public static void Open()
        {
            try { if (FilePath != null) Process.Start(new ProcessStartInfo(FilePath) { UseShellExecute = true }); }
            catch (Exception ex) { W("Open log failed: " + ex.Message); }
        }

        /// <summary>Short stack of who called, for show/hide events.</summary>
        public static string Caller()
        {
            var st = new StackTrace(2, false);
            var sb = new StringBuilder();
            for (int i = 0; i < Math.Min(5, st.FrameCount); i++)
            {
                var m = st.GetFrame(i)?.GetMethod();
                if (m == null) continue;
                if (sb.Length > 0) sb.Append(" <- ");
                sb.Append(m.DeclaringType != null ? m.DeclaringType.Name + "." : "").Append(m.Name);
            }
            return sb.ToString();
        }
    }
}
