using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace ChristmasTree
{
    /// <summary>Owns the tray icon, the menu, the settings and the tree window.</summary>
    sealed class App : Application
    {
        // Size ids as stored in settings (0-3 match version 1; Very small was added later as 4),
        // and the order they appear in the menu.
        static readonly string[] SizeNames = { "Small", "Medium", "Large", "Huge", "Very small" };
        static readonly int[] SizeMenuOrder = { 4, 0, 1, 2, 3 };
        // Each size is a share of the screen's usable height (Huge fills it); the width keeps the tree's shape.
        static readonly double[] SizeShare = { 0.25, 0.35, 0.50, 1.00, 0.15 };
        const double TreeAspect = 0.77;   // matches the scene (snow base and tree), so the tree fills the window's height
        static readonly string[] SpinNames = { "Off", "Slow", "Normal", "Fast" };
        static readonly double[] SpinSpeeds = { 0, 7, 15, 36 };
        static readonly string[] LightNames = { "Multicolor", "Rainbow", "Warm white", "White" };
        static readonly string[] EffectNames = { "Steady (no flashing)", "Gentle glow", "Twinkle" };
        static readonly string[] CornerNames = { "Bottom right", "Bottom left", "Top right", "Top left" };

        Settings settings;
        TreeWindow tree;
        TrayIcon tray;
        readonly SoundPlayer sound = new SoundPlayer();
        readonly List<Action> refreshers = new List<Action>();
        readonly DispatcherTimer heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        string lastBeat;
        bool exiting;

        public override void Initialize()
        {
            Styles.Add(new FluentTheme());
            RequestedThemeVariant = ThemeVariant.Default;
            Name = "Christmas Tree";
        }

        public override void OnFrameworkInitializationCompleted()
        {
            settings = Settings.Load();
            tree = new TreeWindow();
            tree.Moved += () => { RefitIfScreenChanged(); SavePosition(); };

            ApplyAll();
            BuildMenus();

            // restore position
            var rect = SizeInPixels(settings.Size);
            if (settings.Left.HasValue && settings.Top.HasValue && OnScreen(new PixelRect(settings.Left.Value, settings.Top.Value, rect.Width, rect.Height)))
                tree.Position = new PixelPoint(settings.Left.Value, settings.Top.Value);
            else PlaceInCorner(0);

            Log.W(string.Format("Settings: size={0} topmost={1} spin={2} lights={3} effect={4} snow={5} visible={6} realistic={7} pos={8},{9} autostart={10} sound={11} volume={12}",
                SizeNames[settings.Size], settings.Topmost, SpinNames[settings.SpinSpeed], LightNames[settings.LightMode],
                EffectNames[settings.LightEffect], settings.Snow, settings.Visible, settings.Realistic, settings.Left, settings.Top, Autostart.IsEnabled(),
                SoundPlayer.ModeNames[settings.Sound], SoundPlayer.VolumeNames[settings.Volume]));

            SetVisible(settings.Visible, "startup");
            SingleInstance.Listen(() => Dispatcher.UIThread.Post(() => SetVisible(true, "second launch")));
            AppDomain.CurrentDomain.ProcessExit += (s, e) => sound.Stop();
            heartbeat.Tick += (s, e) => Heartbeat();
            heartbeat.Start();

            base.OnFrameworkInitializationCompleted();
        }

        // ---------------- settings ----------------
        void ApplyAll()
        {
            settings.Size = Clamp(settings.Size, 0, SizeNames.Length - 1);
            settings.SpinSpeed = Clamp(settings.SpinSpeed, 0, 3);
            settings.LightMode = Clamp(settings.LightMode, 0, 3);
            settings.LightEffect = Clamp(settings.LightEffect, 0, 2);
            settings.Sound = Clamp(settings.Sound, 0, SoundPlayer.ModeNames.Length - 1);
            settings.Volume = Clamp(settings.Volume, 0, SoundPlayer.VolumeNames.Length - 1);
            tree.Renderer.Realistic = settings.Realistic;
            tree.Renderer.LightMode = settings.LightMode;
            tree.Renderer.LightEffect = settings.LightEffect;
            tree.SpinSpeed = SpinSpeeds[settings.SpinSpeed];
            tree.Snow = settings.Snow;
            tree.AlwaysOnTop = settings.Topmost;
            var dims = TreeDims(settings.Size);
            tree.SetTreeSize(dims.Width, dims.Height);
        }

        static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        void Changed()
        {
            foreach (var r in refreshers) r();
            settings.Save();
            tree.Redraw();
        }

        void SavePosition()
        {
            settings.Left = tree.Position.X;
            settings.Top = tree.Position.Y;
            settings.Save();
        }

        // ---------------- menu ----------------
        abstract class Entry { public string Header; }
        sealed class ActionEntry : Entry { public Action Run; }
        sealed class CheckEntry : Entry { public Func<bool> Get; public Action<bool> Set; }
        sealed class ChoiceEntry : Entry { public string[] Options; public Func<int> Get; public Action<int> Set; }
        sealed class SeparatorEntry : Entry { }
        sealed class LabelEntry : Entry { }   // greyed-out text, not clickable

        List<Entry> MenuModel()
        {
            return new List<Entry>
            {
                new LabelEntry { Header = "Desktop Christmas Tree v" + Program.Version },
                new SeparatorEntry(),
                new CheckEntry { Header = "Show tree", Get = () => settings.Visible, Set = v => SetVisible(v, "menu: Show tree") },
                new SeparatorEntry(),
                new ChoiceEntry { Header = "Tree style", Options = new[] { "Realistic", "Low-poly (classic)" },
                    Get = () => settings.Realistic ? 0 : 1, Set = i => { settings.Realistic = i == 0; tree.Renderer.Realistic = settings.Realistic; Log.W("Tree style -> " + (i == 0 ? "realistic" : "low-poly")); } },
                new ChoiceEntry { Header = "Light colors", Options = LightNames,
                    Get = () => settings.LightMode, Set = i => { settings.LightMode = i; tree.Renderer.LightMode = i; } },
                new ChoiceEntry { Header = "Light effect", Options = EffectNames,
                    Get = () => settings.LightEffect, Set = i => { settings.LightEffect = i; tree.Renderer.LightEffect = i; } },
                new ChoiceEntry { Header = "Spin", Options = SpinNames,
                    Get = () => settings.SpinSpeed, Set = i => { settings.SpinSpeed = i; tree.SpinSpeed = SpinSpeeds[i]; } },
                new ChoiceEntry { Header = "Size", Options = Array.ConvertAll(SizeMenuOrder, id => SizeNames[id]),
                    Get = () => Array.IndexOf(SizeMenuOrder, settings.Size), Set = i => SetSize(SizeMenuOrder[i]) },
                new SeparatorEntry(),
                new CheckEntry { Header = "Always on top", Get = () => settings.Topmost,
                    Set = v => { settings.Topmost = v; tree.AlwaysOnTop = v; tree.ApplyLayer(); Log.W("Always on top -> " + v); } },
                new CheckEntry { Header = "Falling snow", Get = () => settings.Snow, Set = v => { settings.Snow = v; tree.Snow = v; } },
                new ChoiceEntry { Header = "Sound", Options = SoundPlayer.ModeNames,
                    Get = () => settings.Sound, Set = i => { settings.Sound = i; UpdateSound(); } },
                new ChoiceEntry { Header = "Volume", Options = Array.ConvertAll(SoundPlayer.VolumeMenuOrder, id => SoundPlayer.VolumeNames[id]),
                    Get = () => Array.IndexOf(SoundPlayer.VolumeMenuOrder, settings.Volume), Set = i => { settings.Volume = SoundPlayer.VolumeMenuOrder[i]; UpdateSound(); } },
                new ChoiceEntry { Header = "Move to corner", Options = CornerNames, Get = () => -1,
                    Set = i => { SetVisible(true, "menu: Move to " + CornerNames[i]); PlaceInCorner(i); SavePosition(); } },
                new SeparatorEntry(),
                new CheckEntry { Header = Autostart.Label, Get = Autostart.IsEnabled, Set = v =>
                    {
                        try { Autostart.Set(v); }
                        catch (Exception ex) { Log.W("Autostart change failed: " + ex.Message); }
                    } },
                new ActionEntry { Header = "Open diagnostics log", Run = Log.Open },
                new SeparatorEntry(),
                new ActionEntry { Header = "Exit", Run = Exit },
            };
        }

        void BuildMenus()
        {
            var model = MenuModel();

            // tray menu (native on macOS / Linux, Avalonia-drawn on Windows)
            var native = new NativeMenu();
            foreach (var e in model) native.Items.Add(NativeItem(e));

            // the same menu when right-clicking the tree
            var context = new ContextMenu();
            foreach (var e in model) context.Items.Add(ContextItem(e));
            context.Closed += (s, e) => { if (!exiting && settings.Visible) Dispatcher.UIThread.Post(() => { if (!exiting) tree.ApplyLayer(); }); };
            tree.ContextMenu = context;

            tray = new TrayIcon
            {
                Icon = new WindowIcon(LoadAsset("tree.png")),
                ToolTipText = "Christmas Tree",
                Menu = native,
                IsVisible = true,
            };
            tray.Clicked += (s, e) => SetVisible(!settings.Visible, "tray click");
            TrayIcon.SetIcons(this, new TrayIcons { tray });
            foreach (var r in refreshers) r();
        }

        NativeMenuItemBase NativeItem(Entry e)
        {
            if (e is SeparatorEntry) return new NativeMenuItemSeparator();
            var item = new NativeMenuItem(e.Header);
            if (e is LabelEntry) { item.IsEnabled = false; return item; }
            if (e is ActionEntry a) item.Click += (s, ev) => a.Run();
            else if (e is CheckEntry c)
            {
                item.ToggleType = NativeMenuItemToggleType.CheckBox;
                item.Click += (s, ev) => { c.Set(!c.Get()); Changed(); };
                refreshers.Add(() => item.IsChecked = c.Get());
            }
            else if (e is ChoiceEntry ch)
            {
                var sub = new NativeMenu();
                for (int i = 0; i < ch.Options.Length; i++)
                {
                    int idx = i;
                    var opt = new NativeMenuItem(ch.Options[i]);
                    if (ch.Header != "Move to corner") opt.ToggleType = NativeMenuItemToggleType.Radio;
                    opt.Click += (s, ev) => { ch.Set(idx); Changed(); };
                    if (ch.Header != "Move to corner") refreshers.Add(() => opt.IsChecked = ch.Get() == idx);
                    sub.Items.Add(opt);
                }
                item.Menu = sub;
            }
            return item;
        }

        Control ContextItem(Entry e)
        {
            if (e is SeparatorEntry) return new Separator();
            var item = new MenuItem { Header = e.Header };
            if (e is LabelEntry) { item.IsEnabled = false; return item; }
            if (e is ActionEntry a) item.Click += (s, ev) => a.Run();
            else if (e is CheckEntry c)
            {
                item.ToggleType = MenuItemToggleType.CheckBox;
                item.Click += (s, ev) => { c.Set(!c.Get()); Changed(); };
                refreshers.Add(() => item.IsChecked = c.Get());
            }
            else if (e is ChoiceEntry ch)
            {
                for (int i = 0; i < ch.Options.Length; i++)
                {
                    int idx = i;
                    var opt = new MenuItem { Header = ch.Options[i] };
                    if (ch.Header != "Move to corner")
                    {
                        opt.ToggleType = MenuItemToggleType.Radio;
                        opt.GroupName = ch.Header;
                        refreshers.Add(() => opt.IsChecked = ch.Get() == idx);
                    }
                    opt.Click += (s, ev) => { ch.Set(idx); Changed(); };
                    item.Items.Add(opt);
                }
            }
            return item;
        }

        static Stream LoadAsset(string name)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }

        // ---------------- showing, size, position ----------------
        void SetVisible(bool visible, string why)
        {
            Log.W("SetVisible(" + visible + ") because: " + why + "   [" + Log.Caller() + "]");
            settings.Visible = visible;
            if (visible) tree.ShowTree(); else tree.HideTree();
            UpdateSound();
            foreach (var r in refreshers) r();
            settings.Save();
        }

        /// <summary>Play the chosen sound while the tree is shown; silence when it's hidden or off.</summary>
        void UpdateSound()
        {
            int mode = settings.Visible ? settings.Sound : 0;
            if (mode == playingMode && settings.Volume == playingVolume) return;
            playingMode = mode; playingVolume = settings.Volume;
            if (mode == 0) sound.Stop(); else sound.Play(mode, settings.Volume);
        }
        int playingMode, playingVolume = -1;

        void SetSize(int idx)
        {
            var screen = CurrentWorkingArea();
            double sc = Scaling();
            var current = double.IsNaN(tree.Width) ? SizeInPixels(settings.Size)
                          : new PixelSize((int)(tree.Width * sc), (int)(tree.Height * sc));
            var before = new PixelRect(tree.Position, current);
            settings.Size = Clamp(idx, 0, SizeNames.Length - 1);
            var size = SizeInPixels(settings.Size);
            var dims = TreeDims(settings.Size);
            tree.SetTreeSize(dims.Width, dims.Height);
            // grow from the bottom center, but never off the screen
            var r = new PixelRect(before.X + before.Width / 2 - size.Width / 2, before.Bottom - size.Height, size.Width, size.Height);
            tree.Position = KeepOnScreen(r, screen);
            SavePosition();
        }

        double Scaling()
        {
            var s = tree.Screens.ScreenFromWindow(tree) ?? tree.Screens.Primary;
            return s?.Scaling ?? 1.0;
        }

        /// <summary>The tree's size in device-independent pixels, from the height of the screen it's on.</summary>
        Size TreeDims(int sizeIndex)
        {
            var screen = tree.Screens.ScreenFromWindow(tree) ?? tree.Screens.Primary;
            double sc = screen != null && screen.Scaling > 0 ? screen.Scaling : 1;
            double usableH = screen != null ? screen.WorkingArea.Height / sc : 1040;
            double usableW = screen != null ? screen.WorkingArea.Width / sc : 1920;
            double h = usableH * SizeShare[sizeIndex];
            double w = h * TreeAspect;
            if (w > usableW) { w = usableW; h = w / TreeAspect; }   // very tall, narrow screens
            return new Size(Math.Floor(w), Math.Floor(h));
        }

        /// <summary>
        /// Re-fit the tree when the screen it's on changes size (new resolution, scaling, taskbar,
        /// or the tree was dragged to another monitor), keeping its bottom center in place.
        /// </summary>
        void RefitIfScreenChanged()
        {
            var d = TreeDims(settings.Size);
            if (Math.Abs(d.Width - tree.Width) < 2 && Math.Abs(d.Height - tree.Height) < 2) return;
            Log.W("Screen changed: resizing tree from " + tree.Width + "x" + tree.Height + " to " + d.Width + "x" + d.Height);
            SetSize(settings.Size);
        }

        PixelSize SizeInPixels(int sizeIndex)
        {
            double sc = Scaling();
            var d = TreeDims(sizeIndex);
            return new PixelSize((int)(d.Width * sc), (int)(d.Height * sc));
        }

        PixelRect CurrentWorkingArea()
        {
            var s = tree.Screens.ScreenFromWindow(tree) ?? tree.Screens.Primary;
            return s?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
        }

        static PixelPoint KeepOnScreen(PixelRect r, PixelRect wa)
        {
            int x = Math.Max(wa.X, Math.Min(r.X, wa.Right - r.Width));
            int y = Math.Max(wa.Y, Math.Min(r.Y, wa.Bottom - r.Height));
            return new PixelPoint(x, y);
        }

        bool OnScreen(PixelRect r)
        {
            foreach (var s in tree.Screens.All)
            {
                var i = s.WorkingArea.Intersect(r);
                if (i.Width > 60 && i.Height > 60) return true;
            }
            return false;
        }

        /// <param name="corner">0 = bottom right, 1 = bottom left, 2 = top right, 3 = top left.</param>
        void PlaceInCorner(int corner)
        {
            var wa = CurrentWorkingArea();
            var size = SizeInPixels(settings.Size);
            int margin = (int)(30 * Scaling());
            bool right = corner == 0 || corner == 2, bottom = corner == 0 || corner == 1;
            int x = right ? wa.Right - size.Width - margin : wa.X + margin;
            int y = bottom ? wa.Bottom - size.Height : wa.Y;
            tree.Position = new PixelPoint(x, y);
            Log.W("Moved to " + CornerNames[corner] + " at " + tree.Position);
        }

        // ---------------- housekeeping ----------------
        void Heartbeat()
        {
            try
            {
                if (exiting) return;
                if (settings.Visible && !tree.IsVisible) { Log.W("Heartbeat: tree should be visible but isn't, re-showing."); tree.ShowTree(); }
                if (settings.Visible && tree.IsVisible) RefitIfScreenChanged();
                if (settings.Visible && tree.OwnerLost) { Log.W("Heartbeat: desktop owner lost (Explorer restarted?), re-attaching."); tree.ApplyLayer(); }

                string beat = string.Format("visible={0} pos={1} size={2}x{3} topmost={4} scaling={5}",
                    tree.IsVisible, tree.Position, tree.Width, tree.Height, tree.AlwaysOnTop, tree.RenderScaling);
                string stats = " | frame " + tree.AvgFrameMs.ToString("0.0") + "ms every " + tree.FrameInterval + "ms";
                if (beat != lastBeat || DateTime.Now.Second < 5) { Log.W("Heartbeat: " + beat + stats); lastBeat = beat; }
            }
            catch (Exception ex) { Log.W("Heartbeat failed: " + ex.Message); }
        }

        void Exit()
        {
            Log.W("Exit requested.");
            exiting = true;
            heartbeat.Stop();
            SavePosition();
            sound.Dispose();
            if (tray != null) tray.IsVisible = false;
            tree.Close();
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life) life.Shutdown();
        }
    }
}
