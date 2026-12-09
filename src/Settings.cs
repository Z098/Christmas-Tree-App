using System;
using System.IO;
using System.Text.Json;

namespace ChristmasTree
{
    /// <summary>User settings, stored as JSON in the per-user config folder.</summary>
    sealed class Settings
    {
        public int? Left { get; set; }
        public int? Top { get; set; }
        public int Size { get; set; } = 1;          // 0 small, 1 medium, 2 large, 3 huge, 4 very small
        public bool Topmost { get; set; }
        public int SpinSpeed { get; set; } = 2;     // 0 off, 1 slow, 2 normal, 3 fast
        public int LightMode { get; set; }          // 0 multicolor, 1 rainbow, 2 warm white, 3 white
        public int LightEffect { get; set; } = 2;   // 0 steady, 1 gentle glow, 2 twinkle
        public bool Snow { get; set; }
        public bool Visible { get; set; } = true;
        public bool Realistic { get; set; } = true;
        public int Sound { get; set; }              // 0 off, 1 carols, 2 sleigh bells
        public int Volume { get; set; } = 1;        // 0 low, 1 medium, 2 high, 3 very low, 4 very high

        /// <summary>%APPDATA%\DesktopChristmasTree, ~/Library/Application Support/DesktopChristmasTree, or ~/.config/DesktopChristmasTree.</summary>
        public static string Folder
        {
            get
            {
                string baseDir;
                if (OperatingSystem.IsMacOS())
                    baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
                else if (OperatingSystem.IsWindows())
                    baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                else
                {
                    baseDir = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                    if (string.IsNullOrEmpty(baseDir))
                        baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
                }
                string dir = Path.Combine(baseDir, "DesktopChristmasTree");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        static string FilePath { get { return Path.Combine(Folder, "settings.json"); } }

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            }
            catch (Exception ex) { Log.W("Settings load failed: " + ex.Message); }

            var s = new Settings();
            if (OperatingSystem.IsWindows()) s.ImportFromV1Registry();
            return s;
        }

        public void Save()
        {
            try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
            catch (Exception ex) { Log.W("Settings save failed: " + ex.Message); }
        }

        /// <summary>Version 1.x (Windows only) kept its settings in the registry; carry them over once.</summary>
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        void ImportFromV1Registry()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\DesktopChristmasTree"))
                {
                    if (k == null) return;
                    Func<string, int, int> get = (name, def) => k.GetValue(name) is int v ? v : def;
                    if (k.GetValue("Left") is int l) Left = l;
                    if (k.GetValue("Top") is int t) Top = t;
                    Size = get("Size", 1);
                    Topmost = get("Topmost", 0) == 1;
                    SpinSpeed = get("SpinSpeed", get("Spin", 1) == 1 ? 2 : 0);
                    LightMode = get("LightMode", get("WarmLights", 0) == 1 ? 2 : 0);
                    LightEffect = get("LightEffect", get("Twinkle", 1) == 1 ? 2 : 0);
                    Snow = get("Snow", 0) == 1;
                    Visible = get("Visible", 1) == 1;
                    Realistic = get("Realistic", 1) == 1;
                    Log.W("Imported settings from version 1.x");
                }
            }
            catch (Exception ex) { Log.W("Registry import failed: " + ex.Message); }
        }
    }
}
