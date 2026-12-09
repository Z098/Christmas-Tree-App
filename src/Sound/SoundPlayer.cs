using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace ChristmasTree
{
    /// <summary>
    /// Plays the generated sounds on a loop with each system's built-in audio:
    /// Windows PlaySound, macOS afplay, Linux pw-play / paplay / aplay.
    /// </summary>
    sealed class SoundPlayer : IDisposable
    {
        public static readonly string[] ModeNames = { "Off", "Christmas carols", "Sleigh bells" };
        // Volume ids as stored in settings (0-2 from earlier versions; the quietest and loudest were added later),
        // the order they appear in the menu, and their loudness. Each step is roughly 8-9 dB.
        public static readonly string[] VolumeNames = { "Low", "Medium", "High", "Very low", "Very high" };
        public static readonly int[] VolumeMenuOrder = { 3, 0, 1, 2, 4 };
        static readonly double[] Volumes = { 0.06, 0.16, 0.4, 0.022, 0.9 };

        readonly object gate = new object();
        readonly object cacheGate = new object();   // generating can take a second; don't block Stop() on it
        readonly float[][] cache = new float[3][];
        CancellationTokenSource cts;
        GCHandle pinned;           // Windows: PlaySound reads the WAV from memory while it plays
        Process child;             // macOS / Linux: the player process
        int generation;

        /// <summary>Start (or switch to) a sound; mode 0 stops.</summary>
        public void Play(int mode, int volume)
        {
            Stop();
            if (mode <= 0 || mode >= ModeNames.Length) return;
            var token = (cts = new CancellationTokenSource()).Token;
            int gen = ++generation;
            Task.Run(() =>
            {
                try
                {
                    float[] samples;
                    lock (cacheGate)
                    {
                        if (cache[mode] == null)
                        {
                            var sw = Stopwatch.StartNew();
                            cache[mode] = mode == 1 ? Synth.CarolMedley() : Synth.SleighBells();
                            Log.W("Sound: generated " + ModeNames[mode] + " in " + sw.ElapsedMilliseconds + "ms");
                        }
                        samples = cache[mode];
                    }
                    if (token.IsCancellationRequested) return;
                    byte[] wav = Synth.ToWav(samples, Volumes[Math.Max(0, Math.Min(Volumes.Length - 1, volume))], mode == 2 ? Synth.BellRate : Synth.Rate, mode == 2 ? 2 : 1);
                    if (OperatingSystem.IsWindows()) PlayWindows(wav, gen);
                    else PlayWithProcess(wav, mode, token);
                }
                catch (Exception ex) { Log.W("Sound failed: " + ex.Message); }
            });
            Log.W("Sound -> " + ModeNames[mode] + ", volume " + VolumeNames[Math.Max(0, Math.Min(VolumeNames.Length - 1, volume))]);
        }

        public void Stop()
        {
            lock (gate)
            {
                generation++;
                cts?.Cancel(); cts = null;
                if (OperatingSystem.IsWindows())
                {
                    PlaySound(IntPtr.Zero, IntPtr.Zero, 0);
                    if (pinned.IsAllocated) pinned.Free();
                }
                try { if (child != null && !child.HasExited) child.Kill(); } catch { }
                child = null;
            }
        }

        // ---------- Windows ----------
        void PlayWindows(byte[] wav, int gen)
        {
            lock (gate)
            {
                if (gen != generation) return;   // stopped or replaced while generating
                pinned = GCHandle.Alloc(wav, GCHandleType.Pinned);
                if (!PlaySound(pinned.AddrOfPinnedObject(), IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_LOOP | SND_NODEFAULT))
                    Log.W("Sound: PlaySound failed");
            }
        }

        const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4, SND_LOOP = 0x8;
        [DllImport("winmm.dll", EntryPoint = "PlaySoundW")] static extern bool PlaySound(IntPtr sound, IntPtr hmod, uint flags);

        // ---------- macOS / Linux ----------
        static string FindPlayer(out string args)
        {
            args = "";
            if (OperatingSystem.IsMacOS()) return "/usr/bin/afplay";
            foreach (var (exe, a) in new[] { ("pw-play", ""), ("paplay", ""), ("aplay", "-q") })
            {
                foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin").Split(':'))
                {
                    string p = Path.Combine(dir, exe);
                    if (File.Exists(p)) { args = a; return p; }
                }
            }
            return null;
        }

        void PlayWithProcess(byte[] wav, int mode, CancellationToken token)
        {
            string player = FindPlayer(out string extra);
            if (player == null)
            {
                Log.W("Sound: no audio player found (install pipewire, pulseaudio-utils or alsa-utils)");
                return;
            }
            string file = Path.Combine(Path.GetTempPath(), "christmas-tree-" + Environment.ProcessId + "-" + mode + ".wav");
            File.WriteAllBytes(file, wav);
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var psi = new ProcessStartInfo(player) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                    if (extra.Length > 0) psi.ArgumentList.Add(extra);
                    psi.ArgumentList.Add(file);
                    Process p;
                    lock (gate)
                    {
                        if (token.IsCancellationRequested) break;
                        p = child = Process.Start(psi);
                    }
                    var started = DateTime.UtcNow;
                    while (!p.WaitForExit(250)) if (token.IsCancellationRequested) break;
                    if (token.IsCancellationRequested) break;
                    if (p.ExitCode != 0 && (DateTime.UtcNow - started).TotalSeconds < 2)
                    {
                        Log.W("Sound: " + Path.GetFileName(player) + " failed: " + p.StandardError.ReadToEnd().Trim());
                        break;   // don't spin if the player can't play at all
                    }
                }
            }
            finally
            {
                try { File.Delete(file); } catch { }
            }
        }

        public void Dispose() { Stop(); }
    }
}
