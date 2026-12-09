using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace ChristmasTree
{
    /// <summary>The borderless, transparent window the tree is drawn in.</summary>
    sealed class TreeWindow : Window
    {
        public readonly TreeRenderer Renderer = new TreeRenderer();
        public double SpinSpeed = 15;          // degrees per second, 0 = still
        public bool Snow;
        public bool AlwaysOnTop;
        public double AvgFrameMs;
        public event Action Moved;

        readonly Image image = new Image { Stretch = Stretch.Fill };
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        readonly DispatcherTimer moveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        readonly Stopwatch clock = Stopwatch.StartNew();
        double angle, lastT;
        IPresenter presenter;
        Win32Layer win32;
        IntPtr nsWindow, xid;
        bool firstFrameLogged;

        public int FrameInterval { get { return (int)timer.Interval.TotalMilliseconds; } }
        public bool OwnerLost { get { return win32 != null && !AlwaysOnTop && win32.OwnerLost; } }
        bool Animating { get { return SpinSpeed > 0 || Snow || Renderer.LightsAnimate; } }

        public TreeWindow()
        {
            Title = "Christmas Tree";
            SystemDecorations = SystemDecorations.None;
            CanResize = false;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = Brushes.Transparent;
            TransparencyBackgroundFallback = Brushes.Transparent;
            if (!OperatingSystem.IsWindows())
            {
                // macOS/Linux draw through Avalonia into a transparent window.
                TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
                Content = image;
            }

            timer.Tick += (s, e) => Frame();
            moveDebounce.Tick += (s, e) => { moveDebounce.Stop(); Moved?.Invoke(); };
            PositionChanged += (s, e) => { moveDebounce.Stop(); moveDebounce.Start(); };
            ScalingChanged += (s, e) => { ResizeSurface(); Redraw(); };
            PointerPressed += OnPointerPressed;
        }

        void OnPointerPressed(object sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                try { BeginMoveDrag(e); } catch (Exception ex) { Log.W("Drag failed: " + ex.Message); }
            }
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            if (presenter != null) return;
            var h = TryGetPlatformHandle();
            Log.W("Tree window opened, handle=" + (h == null ? "none" : h.HandleDescriptor + " 0x" + h.Handle.ToInt64().ToString("X")) +
                  " scaling=" + RenderScaling);
            if (OperatingSystem.IsWindows() && h != null)
                presenter = win32 = new Win32Layer(h.Handle);
            else
            {
                presenter = new BitmapPresenter(image);
                if (h != null)
                {
                    if (OperatingSystem.IsMacOS()) nsWindow = MacLayer.ToNSWindow(h.Handle, h.HandleDescriptor);
                    else if (OperatingSystem.IsLinux()) xid = h.Handle;
                }
            }
            ResizeSurface();
            ApplyLayer();
            lastT = clock.Elapsed.TotalSeconds;
            Frame();
            if (Animating) timer.Start();
        }

        /// <summary>Desktop layer (behind windows) or always on top, for the current platform.</summary>
        public void ApplyLayer()
        {
            Topmost = AlwaysOnTop;
            if (win32 != null) win32.SetLayer(AlwaysOnTop);
            else if (nsWindow != IntPtr.Zero) MacLayer.SetLayer(nsWindow, AlwaysOnTop);
            else if (xid != IntPtr.Zero) X11Layer.SetLayer(xid, AlwaysOnTop);
        }

        public void SetTreeSize(double w, double h)
        {
            Width = w; Height = h;
            ResizeSurface();
            Redraw();
        }

        void ResizeSurface()
        {
            if (presenter == null || double.IsNaN(Width)) return;
            double s = RenderScaling;
            presenter.Resize((int)Math.Round(Width * s), (int)Math.Round(Height * s));
        }

        public void ShowTree()
        {
            if (!IsVisible) Show();
            ApplyLayer();
            lastT = clock.Elapsed.TotalSeconds;
            Redraw();
        }

        public void HideTree()
        {
            timer.Stop();
            Hide();
        }

        /// <summary>Draw a frame now and restart the animation timer if anything is moving.</summary>
        public void Redraw()
        {
            if (!IsVisible) return;
            Frame();
            if (Animating && !timer.IsEnabled) timer.Start();
        }

        void Frame()
        {
            if (presenter == null || !IsVisible) { timer.Stop(); return; }
            double t = clock.Elapsed.TotalSeconds;
            double dt = Math.Min(0.25, t - lastT);
            lastT = t;
            angle = (angle + dt * SpinSpeed) % 360.0;

            double started = clock.Elapsed.TotalMilliseconds;
            var canvas = presenter.BeginFrame();
            if (canvas == null) return;
            int pw = canvas.DeviceClipBounds.Width, ph = canvas.DeviceClipBounds.Height;
            Renderer.Render(canvas, pw, ph, angle, t, Snow);
            presenter.EndFrame();

            // Adapt the frame rate to how long drawing takes, so slower PCs aren't kept busy.
            double ms = clock.Elapsed.TotalMilliseconds - started;
            AvgFrameMs = AvgFrameMs <= 0 ? ms : AvgFrameMs * 0.9 + ms * 0.1;
            int want = Math.Max(33, Math.Min(100, (int)(AvgFrameMs * 2.0)));
            if (Math.Abs(want - FrameInterval) > 4) timer.Interval = TimeSpan.FromMilliseconds(want);
            if (!firstFrameLogged) { firstFrameLogged = true; Log.W("First frame drawn " + pw + "x" + ph + " in " + ms.ToString("0.0") + "ms"); }

            if (!Animating) timer.Stop();
        }

        protected override void OnClosed(EventArgs e)
        {
            timer.Stop();
            presenter?.Dispose();
            Renderer.Dispose();
            base.OnClosed(e);
        }
    }
}
