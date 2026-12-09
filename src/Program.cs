using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using SkiaSharp;

namespace ChristmasTree
{
    static class Program
    {
        public static readonly string Version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "?";

        [STAThread]
        public static int Main(string[] args)
        {
            // Developer aid: render still frames to PNG without opening a window (used by CI).
            if (args.Length >= 2 && args[0] == "--render-test")
                return RenderTest(args);

            Log.Init();
            if (SingleInstance.SignalExisting())
            {
                Log.W("Second launch: already running, asked it to show the tree.");
                return 0;
            }

            Log.W("==== Start v" + Version + "  exe=" + Environment.ProcessPath + "  OS=" + Environment.OSVersion +
                  "  arch=" + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture + "  .NET=" + Environment.Version);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.W("UNHANDLED: " + e.ExceptionObject);

            try
            {
                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
            }
            catch (Exception ex)
            {
                Log.W("FATAL: " + ex);
                throw;
            }
            Log.W("==== Exit");
            return 0;
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            return AppBuilder.Configure<App>()
                .UsePlatformDetect()
                // Windows: software rendering into a normal (redirected) window. The tree itself is shown
                // through a per-pixel-alpha layered window (see Win32Layer), not through Avalonia's renderer.
                .With(new Win32PlatformOptions
                {
                    RenderingMode = new[] { Win32RenderingMode.Software },
                    CompositionMode = new[] { Win32CompositionMode.RedirectionSurface },
                })
                .With(new MacOSPlatformOptions { ShowInDock = false })
                .LogToTrace();
        }

        /// <summary>--render-test out.png [style] [width] [angle]; style = real | low | warm | white | rainbow.</summary>
        static int RenderTest(string[] args)
        {
            string path = args[1];
            string style = args.Length > 2 ? args[2] : "real";
            int w = args.Length > 3 ? int.Parse(args[3]) : 520, h = (int)(w / 0.77);
            double angle = args.Length > 4 ? double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 30;
            using (var r = new TreeRenderer
            {
                Realistic = style != "low",
                LightMode = style == "rainbow" ? 1 : style == "warm" ? 2 : style == "white" ? 3 : 0,
            })
            using (var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                var c = surface.Canvas;
                var sw = Stopwatch.StartNew();
                const int frames = 20;
                for (int i = 0; i < frames; i++)
                {
                    c.Clear(new SKColor(58, 110, 165)); // desktop-ish blue so transparency is visible
                    r.Render(c, w, h, angle + i * 0.5, 1.7, false);
                }
                Console.WriteLine("style=" + style + " size=" + w + "x" + h + " tufts=" + r.TuftCount +
                                  " avg frame ms: " + (sw.Elapsed.TotalMilliseconds / frames).ToString("0.0"));
                c.Clear(new SKColor(58, 110, 165));
                r.Render(c, w, h, angle, 1.7, false);
                using (var img = surface.Snapshot())
                using (var data = img.Encode(SKEncodedImageFormat.Png, 90))
                using (var f = File.Create(path))
                    data.SaveTo(f);
            }
            return 0;
        }
    }

    /// <summary>One copy per user: a second launch tells the running copy to show its tree, then exits.</summary>
    static class SingleInstance
    {
        static string PipeName { get { return "DesktopChristmasTree-" + Environment.UserName; } }

        public static bool SignalExisting()
        {
            try
            {
                using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    c.Connect(300);
                    c.WriteByte(1);
                    c.Flush();
                    return true;
                }
            }
            catch { return false; }
        }

        public static void Listen(Action onShow)
        {
            var t = new Thread(() =>
            {
                int failures = 0;
                while (failures < 20)
                {
                    try
                    {
                        using (var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1))
                        {
                            s.WaitForConnection();
                            s.ReadByte();
                            Log.W("Show signal received from a second launch.");
                            onShow();
                        }
                        failures = 0;
                    }
                    catch (IOException ex)
                    {
                        // On macOS/Linux a crashed earlier run can leave its socket file behind.
                        failures++;
                        Log.W("Single-instance listener: " + ex.Message);
                        try
                        {
                            if (!OperatingSystem.IsWindows())
                                File.Delete(Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + PipeName));
                        }
                        catch { }
                        Thread.Sleep(500);
                    }
                    catch (Exception ex) { failures++; Log.W("Single-instance listener: " + ex.Message); Thread.Sleep(500); }
                }
            }) { IsBackground = true, Name = "SingleInstance" };
            t.Start();
        }
    }
}
