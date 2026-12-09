using System;
using System.IO;

namespace ChristmasTree
{
    /// <summary>"Start with Windows / at login" for each platform.</summary>
    static class Autostart
    {
        const string Name = "DesktopChristmasTree";
        const string MacLabel = "com.z098.christmastree";

        /// <summary>The program to launch. On macOS, the executable inside the .app bundle.</summary>
        static string ExePath { get { return Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ChristmasTree"); } }

        static string MacPlist
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", MacLabel + ".plist"); }
        }

        static string LinuxDesktopFile
        {
            get
            {
                string cfg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                if (string.IsNullOrEmpty(cfg)) cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
                return Path.Combine(cfg, "autostart", "christmas-tree.desktop");
            }
        }

        public static string Label
        {
            get { return OperatingSystem.IsWindows() ? "Start with Windows" : "Start at login"; }
        }

        public static bool IsEnabled()
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                        return k?.GetValue(Name) is string v && v.IndexOf(ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (OperatingSystem.IsMacOS()) return File.Exists(MacPlist);
                return File.Exists(LinuxDesktopFile);
            }
            catch { return false; }
        }

        public static void Set(bool enable)
        {
            if (OperatingSystem.IsWindows())
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (enable) k.SetValue(Name, "\"" + ExePath + "\"");
                    else if (k.GetValue(Name) != null) k.DeleteValue(Name);
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                if (!enable) { if (File.Exists(MacPlist)) File.Delete(MacPlist); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(MacPlist));
                File.WriteAllText(MacPlist,
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                    "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
                    "<plist version=\"1.0\"><dict>\n" +
                    "  <key>Label</key><string>" + MacLabel + "</string>\n" +
                    "  <key>ProgramArguments</key><array><string>" + System.Security.SecurityElement.Escape(ExePath) + "</string></array>\n" +
                    "  <key>RunAtLoad</key><true/>\n" +
                    "</dict></plist>\n");
            }
            else
            {
                if (!enable) { if (File.Exists(LinuxDesktopFile)) File.Delete(LinuxDesktopFile); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(LinuxDesktopFile));
                File.WriteAllText(LinuxDesktopFile,
                    "[Desktop Entry]\nType=Application\nName=Desktop Christmas Tree\n" +
                    "Exec=\"" + ExePath + "\"\nX-GNOME-Autostart-enabled=true\nNoDisplay=false\n");
            }
            Log.W("Autostart -> " + enable);
        }
    }
}
