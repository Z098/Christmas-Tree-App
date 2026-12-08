using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Desktop Christmas Tree")]
[assembly: AssemblyProduct("Desktop Christmas Tree")]
[assembly: AssemblyDescription("A spinning 3D Christmas tree for your desktop")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace ChristmasTree
{
    static class Program
    {
        const string ShowEventName = "DesktopChristmasTree_Show_7f3c";

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            // Developer aid: render a still frame to PNG (used to check the drawing without a desktop).
            if (args.Length >= 2 && args[0] == "--render-test")
                return RenderTest(args[1], args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 0);

            // Single instance: a second launch just asks the running copy to show its tree.
            Log.Init();
            bool createdNew;
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName, out createdNew);
            if (!createdNew) { Log.W("Second launch: already running, signalling it to show the tree."); showEvent.Set(); return 0; }

            Log.W("==== Start v" + Assembly.GetExecutingAssembly().GetName().Version + "  exe=" + Application.ExecutablePath +
                  "  OS=" + Environment.OSVersion + "  64bit=" + Environment.Is64BitProcess + "  CLR=" + Environment.Version);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.W("UNHANDLED: " + e.ExceptionObject);

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) =>
            {
                Log.W("THREAD EXCEPTION: " + e.Exception);
                MessageBox.Show(e.Exception.Message, "Christmas Tree", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };

            using (var app = new TrayApp())
            {
                var listener = new Thread(() =>
                {
                    while (true)
                    {
                        showEvent.WaitOne();
                        Log.W("Show signal received from a second launch.");
                        try { app.Invoke(new Action(() => app.SetVisible(true, "second launch"))); } catch (Exception ex) { Log.W("Show signal failed: " + ex.Message); }
                    }
                }) { IsBackground = true };
                listener.Start();
                Application.Run(app.Context);
            }
            Log.W("==== Exit");
            GC.KeepAlive(showEvent);
            return 0;
        }

        static int RenderTest(string path, double angle)
        {
            string style = Environment.GetEnvironmentVariable("TREE_STYLE") ?? "real";
            int w = int.Parse(Environment.GetEnvironmentVariable("TREE_W") ?? "520"), h = w * 72 / 52;
            var r = new TreeRenderer { Realistic = style != "low", LightMode = style == "warm" ? 2 : style == "white" ? 3 : style == "rainbow" ? 1 : 0 };
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                var sw = Stopwatch.StartNew();
                const int frames = 20;
                for (int i = 0; i < frames; i++)
                {
                    g.Clear(Color.FromArgb(255, 58, 110, 165)); // desktop-ish blue so transparency is visible
                    r.Render(g, w, h, angle + i * 0.5, 1.7, false);
                }
                Console.WriteLine("tufts=" + r.TuftCount + " avg frame ms: " + (sw.Elapsed.TotalMilliseconds / frames).ToString("0.0"));
                g.Clear(Color.FromArgb(255, 58, 110, 165));
                r.Render(g, w, h, angle, 1.7, false);
                bmp.Save(path, ImageFormat.Png);
            }
            return 0;
        }
    }

    /// <summary>Owns the tray icon, the tree window, and the settings.</summary>
    sealed class TrayApp : IDisposable
    {
        const string SettingsKey = @"Software\DesktopChristmasTree";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "DesktopChristmasTree";

        static readonly string[] SizeNames = { "Small", "Medium", "Large", "Huge" };
        static readonly int[,] SizeDims = { { 180, 250 }, { 260, 360 }, { 380, 525 }, { 520, 720 } };

        public readonly ApplicationContext Context = new ApplicationContext();
        readonly TreeForm form;
        readonly NotifyIcon tray;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem miShow, miTop, miSnow, miStartup, miRealistic, miLowPoly;
        readonly ToolStripMenuItem[] miSpins = new ToolStripMenuItem[4], miLights = new ToolStripMenuItem[4], miEffects = new ToolStripMenuItem[3];
        static readonly string[] EffectNames = { "Steady (no flashing)", "Gentle glow", "Twinkle" };
        int effectIndex = 2;
        static readonly string[] SpinNames = { "Off", "Slow", "Normal", "Fast" };
        static readonly double[] SpinSpeeds = { 0, 7, 15, 36 };   // degrees per second
        static readonly string[] LightNames = { "Multicolor", "Rainbow", "Warm white", "White" };
        int spinIndex = 2, lightIndex = 0;
        readonly ToolStripMenuItem[] miSizes = new ToolStripMenuItem[4];
        readonly double dpiScale = 1.0;
        readonly System.Windows.Forms.Timer heartbeat = new System.Windows.Forms.Timer { Interval = 5000 };
        string lastBeat;
        int sizeIndex = 1;
        bool ready, exiting;

        public TrayApp()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = g.DpiX / 96.0;

            form = new TreeForm();
            form.Moved += SaveSettings;

            menu = new ContextMenuStrip();
            miShow = new ToolStripMenuItem("Show tree") { Checked = true, CheckOnClick = true };
            miShow.Font = new Font(miShow.Font, FontStyle.Bold);
            miShow.Click += (s, e) => SetVisible(miShow.Checked, "menu: Show tree");

            miTop = new ToolStripMenuItem("Always on top") { CheckOnClick = true };
            miTop.Click += (s, e) => { form.SetAlwaysOnTop(miTop.Checked); SaveSettings(); };

            var miSpin = new ToolStripMenuItem("Spin");
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                miSpins[i] = new ToolStripMenuItem(SpinNames[i]);
                miSpins[i].Click += (s, e) => { SetSpin(idx); SaveSettings(); };
                miSpin.DropDownItems.Add(miSpins[i]);
            }

            var miEffect = new ToolStripMenuItem("Light effect");
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                miEffects[i] = new ToolStripMenuItem(EffectNames[i]);
                miEffects[i].Click += (s, e) => { SetEffect(idx); SaveSettings(); };
                miEffect.DropDownItems.Add(miEffects[i]);
            }

            miSnow = new ToolStripMenuItem("Falling snow") { CheckOnClick = true };
            miSnow.Click += (s, e) => { form.Snow = miSnow.Checked; form.Redraw(); SaveSettings(); };

            var miStyle = new ToolStripMenuItem("Tree style");
            miRealistic = new ToolStripMenuItem("Realistic");
            miLowPoly = new ToolStripMenuItem("Low-poly (classic)");
            miRealistic.Click += (s, e) => { SetStyle(true); SaveSettings(); };
            miLowPoly.Click += (s, e) => { SetStyle(false); SaveSettings(); };
            miStyle.DropDownItems.AddRange(new ToolStripItem[] { miRealistic, miLowPoly });

            var miLightCol = new ToolStripMenuItem("Light colors");
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                miLights[i] = new ToolStripMenuItem(LightNames[i]);
                miLights[i].Click += (s, e) => { SetLights(idx); SaveSettings(); };
                miLightCol.DropDownItems.Add(miLights[i]);
            }

            var miSize = new ToolStripMenuItem("Size");
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                miSizes[i] = new ToolStripMenuItem(SizeNames[i]);
                miSizes[i].Click += (s, e) => { SetSize(idx, true); SaveSettings(); };
                miSize.DropDownItems.Add(miSizes[i]);
            }

            var miCorner = new ToolStripMenuItem("Move to corner");
            string[] corners = { "Bottom right", "Bottom left", "Top right", "Top left" };
            for (int i = 0; i < corners.Length; i++)
            {
                int idx = i;
                var it = new ToolStripMenuItem(corners[i]);
                it.Click += (s, e) => { SetVisible(true, "menu: Move to " + corners[idx]); PlaceInCorner(idx); SaveSettings(); };
                miCorner.DropDownItems.Add(it);
            }

            miStartup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true, Checked = IsStartupEnabled() };
            miStartup.Click += (s, e) => SetStartup(miStartup.Checked);

            var miLog = new ToolStripMenuItem("Open diagnostics log");
            miLog.Click += (s, e) => Log.Open();

            var miExit = new ToolStripMenuItem("Exit");
            miExit.Click += (s, e) => Exit();

            menu.Items.AddRange(new ToolStripItem[]
            {
                miShow, new ToolStripSeparator(),
                miStyle, miLightCol, miEffect, miSpin, miSize, new ToolStripSeparator(),
                miTop, miSnow, miCorner, new ToolStripSeparator(),
                miStartup, miLog, new ToolStripSeparator(),
                miExit,
            });

            // Right-clicking the tree opens the same menu. When the menu closes, make sure the tree
            // is still shown and back on top of the z-order (opening a menu can push it behind windows).
            form.ContextMenuStrip = menu;
            menu.Opening += (s, e) => Log.W("Menu opening. Mouse=" + Cursor.Position + " source=" + (menu.SourceControl == null ? "tray" : "tree") + " fg=" + Log.Describe(Log.GetForegroundWindow()));
            menu.Opened += (s, e) => Log.W("Menu opened at " + menu.Bounds + ". Tree visible=" + form.Visible);
            menu.Closing += (s, e) => Log.W("Menu closing, reason=" + e.CloseReason + ". Tree visible=" + form.Visible);
            menu.ItemClicked += (s, e) => Log.W("Menu item clicked: \"" + e.ClickedItem.Text + "\"");
            menu.Closed += (s, e) =>
            {
                Log.W("Menu closed, reason=" + e.CloseReason + ". Tree visible=" + form.Visible + " showChecked=" + miShow.Checked);
                if (exiting || !form.IsHandleCreated) return;
                // Deferred so any menu item's Click (e.g. "Show tree" to hide, or Exit) runs first.
                form.BeginInvoke(new Action(() => { if (!exiting && miShow.Checked && !form.IsDisposed) form.Reassert(); }));
            };

            tray = new NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "Christmas Tree",
                ContextMenuStrip = menu,
                Visible = true,
            };
            tray.MouseClick += (s, e) =>
            {
                Log.W("Tray click: " + e.Button);
                if (e.Button == MouseButtons.Left) SetVisible(!form.Visible, "tray left-click");
            };

            heartbeat.Tick += (s, e) => Heartbeat();
            heartbeat.Start();

            // restore settings
            int? left = null, top = null; bool visible = true; int size = 1; bool realistic = true; int spin = 2, lights = 0, effect = 2;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (k != null)
                    {
                        if (k.GetValue("Left") is int) left = (int)k.GetValue("Left");
                        if (k.GetValue("Top") is int) top = (int)k.GetValue("Top");
                        size = GetInt(k, "Size", 1);
                        miTop.Checked = GetInt(k, "Topmost", 0) == 1;
                        // older versions stored Spin on/off and WarmLights; carry those over
                        spin = GetInt(k, "SpinSpeed", GetInt(k, "Spin", 1) == 1 ? 2 : 0);
                        effect = GetInt(k, "LightEffect", GetInt(k, "Twinkle", 1) == 1 ? 2 : 0);
                        miSnow.Checked = GetInt(k, "Snow", 0) == 1;
                        realistic = GetInt(k, "Realistic", 1) == 1;
                        lights = GetInt(k, "LightMode", GetInt(k, "WarmLights", 0) == 1 ? 2 : 0);
                        visible = GetInt(k, "Visible", 1) == 1;
                    }
                }
            }
            catch { }

            form.Snow = miSnow.Checked;
            SetStyle(realistic);
            SetLights(lights);
            SetEffect(effect);
            SetSpin(spin);
            form.TopMost = miTop.Checked;
            SetSize(size, false);
            if (left.HasValue && top.HasValue && OnScreen(new Rectangle(left.Value, top.Value, form.Width, form.Height)))
                form.Location = new Point(left.Value, top.Value);
            else PlaceInCorner();

            Log.W(string.Format("Settings: size={0} topmost={1} spin={2} lightEffect={3} snow={4} visible={5} savedPos={6},{7} dpiScale={8:0.00} startup={9}",
                sizeIndex, miTop.Checked, SpinNames[spinIndex], EffectNames[effectIndex], miSnow.Checked, visible, left, top, dpiScale, miStartup.Checked));
            ready = true;
            SetVisible(visible, "startup");
        }

        static int GetInt(RegistryKey k, string name, int def)
        {
            object v = k.GetValue(name);
            return v is int ? (int)v : def;
        }

        public void Invoke(Delegate d) { if (form.IsHandleCreated) form.Invoke(d); else d.DynamicInvoke(); }

        public void SetVisible(bool visible, string why)
        {
            Log.W("SetVisible(" + visible + ") because: " + why + "   [" + Log.Caller() + "]");
            if (visible) form.ShowTree(); else form.Hide();
            miShow.Checked = visible;
            SaveSettings();
        }

        void Heartbeat()
        {
            try
            {
                if (!exiting && miShow.Checked)
                {
                    if (!form.IsHandleCreated || !form.Visible) { Log.W("Heartbeat: tree should be visible but isn't, re-showing."); form.ShowTree(); }
                    else if (form.OwnerLost) { Log.W("Heartbeat: desktop owner lost (Explorer restarted?), re-attaching."); form.AttachToDesktop(); }
                }
                string beat;
                if (!form.IsHandleCreated) beat = "handle not created";
                else
                {
                    var c = new Point(form.Left + form.Width / 2, form.Top + form.Height * 2 / 3);
                    IntPtr top = Log.TopWindowAt(c.X, c.Y);
                    beat = string.Format("form.Visible={0} IsWindowVisible={1} iconic={2} topmost={3} {4} {5} | window on top at tree center {6}: {7}{8}",
                        form.Visible, Log.IsWindowVisible(form.Handle), Log.IsIconic(form.Handle), form.TopMost,
                        Log.Rect(form.Handle), Log.Styles(form.Handle), c,
                        top == form.Handle ? "TREE" : Log.Describe(top),
                        (form.FramesFailed > 0 ? " | ULW failures=" + form.FramesFailed + " lastErr=" + form.LastUlwError : ""));
                }
                // Only write when something changed, plus a full line once a minute.
                double avg = form.AvgFrameMs;
                string stats = " | frame " + avg.ToString("0.0") + "ms every " + form.FrameInterval + "ms";
                if (beat != lastBeat || DateTime.Now.Second < 5) { Log.W("Heartbeat: " + beat + stats); lastBeat = beat; }
            }
            catch (Exception ex) { Log.W("Heartbeat failed: " + ex.Message); }
        }

        void SetStyle(bool realistic)
        {
            form.Renderer.Realistic = realistic;
            miRealistic.Checked = realistic; miLowPoly.Checked = !realistic;
            Log.W("Tree style -> " + (realistic ? "realistic" : "low-poly"));
            form.Redraw();
        }

        void SetLights(int idx)
        {
            lightIndex = Math.Max(0, Math.Min(3, idx));
            form.Renderer.LightMode = lightIndex;
            for (int i = 0; i < 4; i++) miLights[i].Checked = i == lightIndex;
            form.Redraw();
        }

        void SetEffect(int idx)
        {
            effectIndex = Math.Max(0, Math.Min(2, idx));
            form.Renderer.LightEffect = effectIndex;
            for (int i = 0; i < 3; i++) miEffects[i].Checked = i == effectIndex;
            form.Redraw();
        }

        void SetSpin(int idx)
        {
            spinIndex = Math.Max(0, Math.Min(3, idx));
            form.SpinSpeed = SpinSpeeds[spinIndex];
            for (int i = 0; i < 4; i++) miSpins[i].Checked = i == spinIndex;
            form.Redraw();
        }

        void SetSize(int idx, bool keepBottomCenter)
        {
            sizeIndex = Math.Max(0, Math.Min(3, idx));
            int w = (int)(SizeDims[sizeIndex, 0] * dpiScale), h = (int)(SizeDims[sizeIndex, 1] * dpiScale);
            int bottom = form.Bottom, mid = form.Left + form.Width / 2;
            bool had = form.Width > 10;
            form.SetTreeSize(w, h);
            if (keepBottomCenter && had) form.Location = KeepOnScreen(new Rectangle(mid - w / 2, bottom - h, w, h));
            for (int i = 0; i < 4; i++) miSizes[i].Checked = i == sizeIndex;
        }

        /// <summary>Shift a rectangle so it fits inside the working area of the screen it's mostly on.</summary>
        static Point KeepOnScreen(Rectangle r)
        {
            var wa = Screen.FromRectangle(r).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(r.Left, wa.Right - r.Width));
            int y = Math.Max(wa.Top, Math.Min(r.Top, wa.Bottom - r.Height));
            return new Point(x, y);
        }

        /// <param name="corner">0 = bottom right, 1 = bottom left, 2 = top right, 3 = top left.</param>
        void PlaceInCorner(int corner = 0)
        {
            // Use the monitor the tree is on now (the primary one if it hasn't been placed yet).
            var wa = form.Width > 10 && OnScreen(form.Bounds) ? Screen.FromRectangle(form.Bounds).WorkingArea : Screen.PrimaryScreen.WorkingArea;
            int margin = (int)(30 * dpiScale);
            bool right = corner == 0 || corner == 2, bottom = corner == 0 || corner == 1;
            int x = right ? wa.Right - form.Width - margin : wa.Left + margin;
            int y = bottom ? wa.Bottom - form.Height : wa.Top;
            form.Location = new Point(x, y);
            Log.W("Moved to corner " + corner + " at " + form.Location);
        }

        static bool OnScreen(Rectangle r)
        {
            foreach (var s in Screen.AllScreens)
            {
                var i = Rectangle.Intersect(s.WorkingArea, r);
                if (i.Width > 60 && i.Height > 60) return true;
            }
            return false;
        }

        void SaveSettings()
        {
            if (!ready) return;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    k.SetValue("Left", form.Left, RegistryValueKind.DWord);
                    k.SetValue("Top", form.Top, RegistryValueKind.DWord);
                    k.SetValue("Size", sizeIndex, RegistryValueKind.DWord);
                    k.SetValue("Topmost", miTop.Checked ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("SpinSpeed", spinIndex, RegistryValueKind.DWord);
                    k.SetValue("LightMode", lightIndex, RegistryValueKind.DWord);
                    k.SetValue("LightEffect", effectIndex, RegistryValueKind.DWord);
                    k.SetValue("Snow", miSnow.Checked ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Realistic", miRealistic.Checked ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("Visible", miShow.Checked ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        static string ExePath { get { return Application.ExecutablePath; } }

        static bool IsStartupEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var v = k == null ? null : k.GetValue(RunValue) as string;
                    return v != null && v.IndexOf(ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        void SetStartup(bool enable)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enable) k.SetValue(RunValue, "\"" + ExePath + "\"");
                    else if (k.GetValue(RunValue) != null) k.DeleteValue(RunValue);
                }
            }
            catch (Exception ex)
            {
                miStartup.Checked = IsStartupEnabled();
                MessageBox.Show("Couldn't change the startup setting:\n" + ex.Message, "Christmas Tree");
            }
        }

        static Icon LoadIcon()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("tree.ico"))
                    return new Icon(s, SystemInformation.SmallIconSize);
            }
            catch { return SystemIcons.Application; }
        }

        void Exit()
        {
            Log.W("Exit requested.");
            exiting = true;
            heartbeat.Stop();
            SaveSettings();
            tray.Visible = false;
            Context.ExitThread();
        }

        public void Dispose()
        {
            tray.Dispose();
            form.Dispose();
            menu.Dispose();
        }
    }

    /// <summary>A borderless per-pixel-alpha (layered) window that draws the tree.</summary>
    sealed class TreeForm : Form
    {
        public event Action Moved;
        public bool Snow;
        public double SpinSpeed = 15;
        bool Animating { get { return SpinSpeed > 0 || Snow || renderer.LightsAnimate; } }

        readonly TreeRenderer renderer = new TreeRenderer();
        public TreeRenderer Renderer { get { return renderer; } }
        public double AvgFrameMs;
        public int FrameInterval { get { return timer.Interval; } }
        public void Redraw() { if (Visible) Frame(); }
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 33 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        double angle, lastT;

        IntPtr memDC, hBitmap, oldBitmap, bits;
        Bitmap surface;
        Graphics gfx;
        int sw, sh;

        public TreeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Christmas Tree";
            timer.Tick += (s, e) => Frame();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        public void SetTreeSize(int w, int h)
        {
            Size = new Size(w, h);
            AllocSurface(w, h);
            if (Visible) Frame();
        }

        public void ShowTree()
        {
            if (!Visible) Show();
            AttachToDesktop();
            lastT = clock.Elapsed.TotalSeconds;
            Frame();
            timer.Start();
        }

        /// <summary>Make sure the tree is shown, back in its layer (desktop or on top), and redrawn.</summary>
        public void Reassert()
        {
            Log.W("Reassert: visible=" + Visible + " topmost=" + TopMost);
            if (!Visible) Show();
            if (TopMost) SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            else AttachToDesktop();
            lastT = clock.Elapsed.TotalSeconds;
            Frame();
            if (Animating) timer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            Log.W("Tree VisibleChanged -> " + Visible + "   [" + Log.Caller() + "]");
            if (!Visible) timer.Stop();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                if (Moved != null) Moved();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Log.W("Tree handle created " + Log.Describe(Handle) + " " + Log.Styles(Handle));
            AttachToDesktop();
        }

        // ---------- desktop layer ----------
        // The tree is "owned" by the shell's desktop window. Owned windows always stay just above their
        // owner, so the tree sits on the wallpaper, below normal program windows, and rises together
        // with the desktop when you press Win+D / Show desktop.
        IntPtr desktopOwner;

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

        /// <summary>True if the desktop owner is gone (e.g. Explorer restarted) and we need to re-attach.</summary>
        public bool OwnerLost
        {
            get { return IsHandleCreated && (desktopOwner == IntPtr.Zero || !IsWindow(desktopOwner)); }
        }

        public void AttachToDesktop()
        {
            if (!IsHandleCreated) return;
            IntPtr owner = FindDesktopWindow();
            if (owner != desktopOwner || GetOwner(Handle) != owner)
            {
                SetOwner(Handle, owner);
                desktopOwner = owner;
                Log.W("Attached to desktop window " + Log.Describe(owner) + " (owner now " + Log.Describe(GetOwner(Handle)) + ")");
            }
            if (!TopMost) SendToBack();
        }

        /// <summary>Move to the bottom of the stack (lands just above the desktop owner), without activating.</summary>
        public new void SendToBack()
        {
            if (!IsHandleCreated || TopMost) return;
            SetWindowPos(Handle, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        public void SetAlwaysOnTop(bool on)
        {
            TopMost = on;
            if (on) SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            else AttachToDesktop();
            Log.W("Always on top -> " + on);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Log.W("Tree handle destroyed   [" + Log.Caller() + "]");
            base.OnHandleDestroyed(e);
        }

        public int FramesFailed, LastUlwError;
        bool firstFrameLogged;

        protected override void WndProc(ref Message m)
        {
            LogMessage(ref m);
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                // Clicking or dragging the tree must not activate it (activation would lift it above programs).
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
            // Save the position when a drag finishes.
            if (m.Msg == WM_EXITSIZEMOVE && Moved != null) Moved();
        }

        void Frame()
        {
            if (!IsHandleCreated || gfx == null) return;
            double t = clock.Elapsed.TotalSeconds;
            double dt = Math.Min(0.25, t - lastT);
            lastT = t;
            angle = (angle + dt * SpinSpeed) % 360.0;

            var started = clock.Elapsed.TotalMilliseconds;
            gfx.Clear(Color.Transparent);
            renderer.Render(gfx, sw, sh, angle, t, Snow);
            gfx.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            // Adapt the frame rate to how long drawing takes, so slower PCs aren't kept busy.
            double ms = clock.Elapsed.TotalMilliseconds - started;
            AvgFrameMs = AvgFrameMs <= 0 ? ms : AvgFrameMs * 0.9 + ms * 0.1;
            int want = Math.Max(33, Math.Min(100, (int)(AvgFrameMs * 2.0)));
            if (Math.Abs(want - timer.Interval) > 4) timer.Interval = want;

            var size = new SIZE { cx = sw, cy = sh };
            var src = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, memDC, ref src, 0, ref blend, ULW_ALPHA))
            {
                LastUlwError = Marshal.GetLastWin32Error();
                if (FramesFailed++ < 5) Log.W("UpdateLayeredWindow FAILED, error=" + LastUlwError + " size=" + sw + "x" + sh);
            }
            else if (!firstFrameLogged) { firstFrameLogged = true; Log.W("First frame drawn OK " + sw + "x" + sh + " at " + Location); }

            // Nothing animating? Then don't keep redrawing.
            if (!Animating) timer.Stop();
            else if (!timer.Enabled && Visible) timer.Start();
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

        void LogMessage(ref Message m)
        {
            switch (m.Msg)
            {
                case 0x0018: Log.W("WM_SHOWWINDOW show=" + m.WParam + " reason=" + m.LParam); break;
                case 0x0047:
                {
                    var wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
                    // skip pure moves while dragging; keep anything that shows, hides, sizes or reorders
                    const uint SWP_NOZORDER = 0x4, SWP_SHOW = 0x40, SWP_HIDE = 0x80, SWP_NOSIZE_ = 0x1;
                    bool interesting = (wp.flags & (SWP_SHOW | SWP_HIDE)) != 0 || (wp.flags & SWP_NOZORDER) == 0 || (wp.flags & SWP_NOSIZE_) == 0;
                    if (interesting)
                        Log.W(string.Format("WM_WINDOWPOSCHANGED flags=0x{0:X} pos=({1},{2}) size={3}x{4} after={5}{6}{7}",
                            wp.flags, wp.x, wp.y, wp.cx, wp.cy, wp.hwndInsertAfter,
                            (wp.flags & SWP_HIDE) != 0 ? " HIDE" : "", (wp.flags & SWP_SHOW) != 0 ? " SHOW" : ""));
                    break;
                }
                case 0x0006: Log.W("WM_ACTIVATE state=" + (m.WParam.ToInt64() & 0xFFFF) + " other=" + Log.Describe(m.LParam)); break;
                case 0x001C: Log.W("WM_ACTIVATEAPP active=" + m.WParam); break;
                case 0x0010: Log.W("WM_CLOSE"); break;
                case 0x0002: Log.W("WM_DESTROY"); break;
                case 0x0112: Log.W("WM_SYSCOMMAND 0x" + (m.WParam.ToInt64() & 0xFFF0).ToString("X")); break;
                case 0x007B: Log.W("WM_CONTEXTMENU at " + m.LParam); break;
                case 0x0204: Log.W("WM_RBUTTONDOWN"); break;
                case 0x0205: Log.W("WM_RBUTTONUP"); break;
                case 0x0201: Log.W("WM_LBUTTONDOWN"); break;
                case 0x0232: Log.W("WM_EXITSIZEMOVE"); break;
                case 0x007E: Log.W("WM_DISPLAYCHANGE"); break;
                case 0x02E0: Log.W("WM_DPICHANGED"); break;
                case 0x0011: Log.W("WM_QUERYENDSESSION"); break;
            }
        }

        void AllocSurface(int w, int h)
        {
            Log.W("AllocSurface " + w + "x" + h);
            FreeSurface();
            sw = w; sh = h;
            IntPtr screen = GetDC(IntPtr.Zero);
            memDC = CreateCompatibleDC(screen);
            ReleaseDC(IntPtr.Zero, screen);
            var bi = new BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER)),
                biWidth = w,
                biHeight = -h, // top-down
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0,
            };
            hBitmap = CreateDIBSection(memDC, ref bi, 0, out bits, IntPtr.Zero, 0);
            oldBitmap = SelectObject(memDC, hBitmap);
            surface = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
            gfx = Graphics.FromImage(surface);
        }

        void FreeSurface()
        {
            if (gfx != null) { gfx.Dispose(); gfx = null; }
            if (surface != null) { surface.Dispose(); surface = null; }
            if (memDC != IntPtr.Zero)
            {
                SelectObject(memDC, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memDC);
                memDC = IntPtr.Zero;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); }
            FreeSurface();
            base.Dispose(disposing);
        }

        // ---------- Win32 ----------
        const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80;
        const int WM_NCLBUTTONDOWN = 0xA1, WM_NCRBUTTONUP = 0xA5, WM_EXITSIZEMOVE = 0x232, HTCAPTION = 2;
        const byte AC_SRC_OVER = 0, AC_SRC_ALPHA = 1;
        const int ULW_ALPHA = 2;

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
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
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] static extern int SetWindowLong32(IntPtr h, int idx, int val);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] static extern IntPtr SetWindowLongPtr64(IntPtr h, int idx, IntPtr val);
        static IntPtr GetOwner(IntPtr h) { return GetWindow(h, 4 /* GW_OWNER */); }
        static void SetOwner(IntPtr h, IntPtr owner)
        {
            const int GWLP_HWNDPARENT = -8;
            if (IntPtr.Size == 8) SetWindowLongPtr64(h, GWLP_HWNDPARENT, owner);
            else SetWindowLong32(h, GWLP_HWNDPARENT, owner.ToInt32());
        }
        static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3, WS_EX_NOACTIVATE = 0x08000000;
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);
    }
}
