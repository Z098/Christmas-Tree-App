using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ChristmasTree
{
    /// <summary>
    /// Generates the app's sounds in code (no recordings): a music-box medley of traditional,
    /// public-domain carols, and soft sleigh bells. Output is 16-bit mono WAV.
    /// </summary>
    static class Synth
    {
        public const int Rate = 22050;

        // Melodies: NOTE+OCTAVE/BEATS, R = rest. All traditional / 19th-century tunes in the public domain.
        const string JingleBells =       // James Lord Pierpont, 1857 (chorus)
            "E5/1 E5/1 E5/2 E5/1 E5/1 E5/2 E5/1 G5/1 C5/1.5 D5/.5 E5/4 " +
            "F5/1 F5/1 F5/1.5 F5/.5 F5/1 E5/1 E5/1 E5/.5 E5/.5 E5/1 D5/1 D5/1 E5/1 D5/2 G5/2 " +
            "E5/1 E5/1 E5/2 E5/1 E5/1 E5/2 E5/1 G5/1 C5/1.5 D5/.5 E5/4 " +
            "F5/1 F5/1 F5/1.5 F5/.5 F5/1 E5/1 E5/1 E5/.5 E5/.5 G5/1 G5/1 F5/1 D5/1 C5/4";
        const string WeWishYou =         // traditional English
            "D5/1 G5/1 G5/.5 A5/.5 G5/.5 F#5/.5 E5/1 E5/1 E5/1 A5/1 A5/.5 B5/.5 A5/.5 G5/.5 F#5/1 D5/1 D5/1 " +
            "B5/1 B5/.5 C6/.5 B5/.5 A5/.5 G5/1 E5/1 D5/.5 D5/.5 E5/1 A5/1 F#5/1 G5/3";
        const string DeckTheHalls =      // traditional Welsh
            "G5/1.5 F5/.5 E5/1 D5/1 C5/1 D5/1 E5/1 C5/1 D5/.5 E5/.5 F5/.5 D5/.5 E5/1.5 D5/.5 C5/1 B4/1 C5/2";
        const string SilentNight =       // Franz Xaver Gruber, 1818
            "G5/1.5 A5/.5 G5/1 E5/3 G5/1.5 A5/.5 G5/1 E5/3 D6/2 D6/1 B5/3 C6/2 C6/1 G5/3 " +
            "A5/2 A5/1 C6/1.5 B5/.5 A5/1 G5/1.5 A5/.5 G5/1 E5/3 A5/2 A5/1 C6/1.5 B5/.5 A5/1 G5/1.5 A5/.5 G5/1 E5/3 " +
            "D6/2 D6/1 F6/1.5 D6/.5 B5/1 C6/3 E6/3 C6/1 G5/1 E5/1 G5/1.5 F5/.5 D5/1 C5/6";

        /// <summary>The carol medley as (name, melody, seconds per beat, repeats).</summary>
        public static readonly (string Name, string Notes, double Beat, int Repeat)[] Carols =
        {
            ("Jingle Bells", JingleBells, 0.30, 2),
            ("We Wish You a Merry Christmas", WeWishYou, 0.36, 2),
            ("Deck the Halls", DeckTheHalls, 0.34, 2),
            ("Silent Night", SilentNight, 0.52, 1),
        };

        static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        /// <summary>Frequency of a note like "F#5"; NaN for a rest.</summary>
        public static double Freq(string note)
        {
            if (note == "R") return double.NaN;
            int octave = note[note.Length - 1] - '0';
            int semis = Array.IndexOf(NoteNames, note.Substring(0, note.Length - 1));
            if (semis < 0) throw new FormatException("bad note " + note);
            int midi = 12 * (octave + 1) + semis;
            return 440.0 * Math.Pow(2, (midi - 69) / 12.0);
        }

        public static List<(string Note, double Beats)> Parse(string melody)
        {
            var list = new List<(string, double)>();
            foreach (var tok in melody.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = tok.Split('/');
                list.Add((parts[0], double.Parse(parts[1], CultureInfo.InvariantCulture)));
            }
            return list;
        }

        // ---------- instruments ----------
        /// <summary>A music-box tine: a few slightly inharmonic partials with a quick attack and long decay.</summary>
        static void MusicBoxNote(float[] buf, int start, double freq, double amp)
        {
            double[] ratio = { 1, 2, 3, 4.16, 5.43 };
            double[] gain = { 1.0, 0.42, 0.18, 0.10, 0.05 };
            double decay = 1.6 * Math.Pow(440 / freq, 0.35);  // higher notes die away faster
            int len = (int)(Rate * Math.Min(3.0, decay * 3.5));
            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                double t = i / (double)Rate;
                double env = Math.Min(1, t / 0.003) * Math.Exp(-t / decay);
                double s = 0;
                for (int p = 0; p < ratio.Length; p++)
                    s += gain[p] * Math.Exp(-t * p * 1.5) * Math.Sin(2 * Math.PI * freq * ratio[p] * t);
                buf[start + i] += (float)(amp * env * s);
            }
        }

        // ---------- pieces ----------
        public static float[] CarolMedley()
        {
            double total = 1.0;
            foreach (var c in Carols)
            {
                double beats = 0; foreach (var n in Parse(c.Notes)) beats += n.Beats;
                total += beats * c.Beat * c.Repeat + 2.5;
            }
            var buf = new float[(int)(Rate * (total + 3))];
            double at = 0.5;
            foreach (var c in Carols)
            {
                var notes = Parse(c.Notes);
                for (int r = 0; r < c.Repeat; r++)
                    foreach (var n in notes)
                    {
                        double f = Freq(n.Note);
                        if (!double.IsNaN(f)) MusicBoxNote(buf, (int)(at * Rate), f, 0.5);
                        at += n.Beats * c.Beat;
                    }
                at += 2.5;  // pause between carols
            }
            Reverb(buf);
            return Trim(buf, (int)(at * Rate));
        }

        // ---------- sleigh bells ----------
        /// <summary>Sleigh bells are rendered at full CD rate: their sparkle sits above 8 kHz.</summary>
        public const int BellRate = 44100;

        /// <summary>How the bells on the strap sound: their size (pitch), how long they ring, how the pellet rattles.</summary>
        public sealed class BellTone
        {
            public string Name;
            public int Count;                     // bells on the strap
            public double F0Lo, F0Hi;             // lowest mode of each bell, Hz (smaller bell = higher)
            public double DecayLo, DecayHi;       // ring time of the lowest mode, seconds
            public int HitsMin, HitsMax;          // pellet clinks per bell per jingle
            public double GapLo, GapHi;           // time between clinks, seconds
            public double Spread;                 // how loosely a jingle's clinks start, seconds
            public double Rattle;                 // metallic noise level
            public double Cutoff;                 // gentle treble roll-off, Hz
            public double Share;                  // share of the bells that sound in each jingle
            public double Attack;                 // seconds; a little softness at the start of each clink
            public int BodyCount;                 // a few larger bells for a fuller, warmer ring underneath
            public double BodyF0Lo, BodyF0Hi, BodyDecayLo, BodyDecayHi, BodyLevel;
            public double Shimmer;                // soft jingling between shakes (0 = none)
            public double Knock;                  // the soft knock of the handle/strap on each down-stroke
            public double Room;                   // how much room echo
        }

        [ThreadStatic] static double currentAttack;
        [ThreadStatic] static BellTone currentTone;

        public static readonly BellTone[] BellTones =
        {
            // Sleigh bells as played in Christmas music: many tiny, bright bells. Each shake's clinks are
            // spread out a little, so every jingle rings out as a short "ch-ch-ching".
            new BellTone { Name = "Jingle stick", Count = 30, F0Lo = 4500, F0Hi = 8000, DecayLo = 0.035, DecayHi = 0.08,
                           HitsMin = 4, HitsMax = 8, GapLo = 0.018, GapHi = 0.04, Spread = 0.09, Rattle = 0.28, Cutoff = 14000, Share = 0.55, Attack = 0.0006,
                           BodyCount = 6, BodyF0Lo = 1800, BodyF0Hi = 3200, BodyDecayLo = 0.14, BodyDecayHi = 0.28, BodyLevel = 0.55,
                           Shimmer = 0.09, Knock = 0.18, Room = 0.12 },
        };

        /// <summary>One small bell on the strap: a few inharmonic ringing modes.</summary>
        sealed class Bell
        {
            public double[] Freq, Decay, Amp;
            // Pre-rendered rings (a few takes with different phases), full and slightly dulled.
            // Mixing a stored ring is far cheaper than synthesizing every clink from scratch.
            public float[][] Full, Dull;
        }

        static float[] RenderRing(Bell b, double bright, Random rnd)
        {
            int len = 0;
            for (int k = 0; k < b.Freq.Length; k++) len = Math.Max(len, (int)(b.Decay[k] * BellRate * 6));
            var ring = new float[len];
            int attack = Math.Max(1, (int)(BellRate * currentAttack));   // a soft start avoids a sharp click
            for (int k = 0; k < b.Freq.Length; k++)
            {
                double w = 2 * Math.PI * Math.Min(20000, b.Freq[k]) / BellRate;
                double damp = Math.Exp(-1.0 / (b.Decay[k] * BellRate));
                double cr = Math.Cos(w) * damp, ci = Math.Sin(w) * damp;
                double phase = rnd.NextDouble() * 2 * Math.PI;
                double re = Math.Cos(phase), im = Math.Sin(phase);
                double a = b.Amp[k] * Math.Pow(bright, k);
                int n = (int)(b.Decay[k] * BellRate * 6);
                for (int i = 0; i < n; i++)
                {
                    ring[i] += (float)(a * im * (i < attack ? i / (double)attack : 1.0));
                    double nr = re * cr - im * ci;
                    im = re * ci + im * cr;
                    re = nr;
                }
            }
            return ring;
        }

        static Bell[] MakeBells(Random rnd, BellTone tone)
        {
            int count = tone.Count;
            var bells = new Bell[count];
            double[] ratios = { 1.0, 1.52, 2.11, 2.73, 3.36 };
            for (int i = 0; i < count; i++)
            {
                double f0 = tone.F0Lo + rnd.NextDouble() * (tone.F0Hi - tone.F0Lo);   // each bell a little different
                var b = new Bell { Freq = new double[ratios.Length], Decay = new double[ratios.Length], Amp = new double[ratios.Length] };
                for (int k = 0; k < ratios.Length; k++)
                {
                    b.Freq[k] = Math.Min(19000, f0 * (ratios[k] + (rnd.NextDouble() - 0.5) * 0.06));
                    b.Decay[k] = (tone.DecayLo + rnd.NextDouble() * (tone.DecayHi - tone.DecayLo)) / (1 + k * 0.7);   // upper modes die away faster
                    b.Amp[k] = 1.0 / (1 + k * 0.9);
                }
                bells[i] = b;
            }
            if (tone.BodyCount <= 0) return bells;
            var all = new Bell[count + tone.BodyCount];
            Array.Copy(bells, all, count);
            for (int i = 0; i < tone.BodyCount; i++)
            {
                double f0 = tone.BodyF0Lo + rnd.NextDouble() * (tone.BodyF0Hi - tone.BodyF0Lo);
                var b = new Bell { Freq = new double[ratios.Length], Decay = new double[ratios.Length], Amp = new double[ratios.Length] };
                for (int k = 0; k < ratios.Length; k++)
                {
                    b.Freq[k] = Math.Min(19000, f0 * (ratios[k] + (rnd.NextDouble() - 0.5) * 0.06));
                    b.Decay[k] = (tone.BodyDecayLo + rnd.NextDouble() * (tone.BodyDecayHi - tone.BodyDecayLo)) / (1 + k * 0.8);
                    b.Amp[k] = tone.BodyLevel / (1 + k * 1.1);
                }
                all[count + i] = b;
            }
            return all;
        }

        /// <summary>
        /// Strike one bell into an interleaved stereo buffer: damped sine modes computed with a rotating
        /// phasor. pan: -1 left .. +1 right; bright: 0..1 dulls the upper modes (distance); pitch: Doppler factor.
        /// </summary>
        static void Strike(float[] lr, int start, Bell b, double amp, double pan, double bright, double pitch, Random rnd)
        {
            double gl = Math.Cos((pan + 1) * Math.PI / 4), gr = Math.Sin((pan + 1) * Math.PI / 4);
            int frames = lr.Length / 2;
            if (Math.Abs(pitch - 1) < 1e-9 && bright >= 0.8)
            {
                // fast path: mix a pre-rendered ring
                bool full = bright >= 0.92;
                var takes = full ? b.Full : b.Dull;
                if (takes == null)
                {
                    takes = new float[3][];
                    for (int i = 0; i < takes.Length; i++) takes[i] = RenderRing(b, full ? 1.0 : 0.85, rnd);
                    if (full) b.Full = takes; else b.Dull = takes;
                }
                var ring = takes[rnd.Next(takes.Length)];
                float fl = (float)(amp * gl), fr = (float)(amp * gr);
                int from = Math.Max(0, -start), to = Math.Min(ring.Length, frames - start);
                for (int i = from; i < to; i++)
                {
                    int f = 2 * (start + i);
                    lr[f] += fl * ring[i];
                    lr[f + 1] += fr * ring[i];
                }
                return;
            }
            for (int k = 0; k < b.Freq.Length; k++)
            {
                double w = 2 * Math.PI * Math.Min(20000, b.Freq[k] * pitch) / BellRate;
                double damp = Math.Exp(-1.0 / (b.Decay[k] * BellRate));
                double cr = Math.Cos(w) * damp, ci = Math.Sin(w) * damp;
                double phase = rnd.NextDouble() * 2 * Math.PI;
                double re = Math.Cos(phase), im = Math.Sin(phase);
                double a = amp * b.Amp[k] * Math.Pow(bright, k);
                int len = (int)(b.Decay[k] * BellRate * 6);
                int attack = Math.Max(1, (int)(BellRate * currentAttack));   // a soft start avoids a sharp click
                for (int i = 0; i < len && start + i < frames; i++)
                {
                    int f = start + i;
                    double v = a * im * (i < attack ? i / (double)attack : 1.0);
                    if (f >= 0) { lr[2 * f] += (float)(gl * v); lr[2 * f + 1] += (float)(gr * v); }
                    double nr = re * cr - im * ci;
                    im = re * ci + im * cr;
                    re = nr;
                }
            }
        }

        /// <summary>The metallic "chh" of the pellets knocking: bright, short noise.</summary>
        static void Rattle(float[] lr, int start, double amp, double pan, Random rnd)
        {
            double gl = Math.Cos((pan + 1) * Math.PI / 4), gr = Math.Sin((pan + 1) * Math.PI / 4);
            int frames = lr.Length / 2, len = (int)(BellRate * 0.08);
            double prevIn = 0, hp = 0;
            for (int i = 0; i < len && start + i < frames; i++)
            {
                double t = i / (double)BellRate;
                double env = Math.Min(1, t / 0.001) * Math.Exp(-t / 0.02);
                double n = rnd.NextDouble() * 2 - 1;
                hp = 0.82 * (hp + n - prevIn);
                prevIn = n;
                int f = start + i;
                if (f >= 0) { lr[2 * f] += (float)(amp * env * gl * hp); lr[2 * f + 1] += (float)(amp * env * gr * hp); }
            }
        }

        /// <summary>
        /// One jingle: a random handful of bells each clink one to four times over up to ~60 ms
        /// (the pellets bouncing), plus a little metallic noise.
        /// </summary>
        static void Shake(float[] lr, double atSeconds, Bell[] bells, double amp, Random rnd,
                          double share, double rattle, double pan, double bright, double pitch)
        {
            var tone = currentTone ?? BellTones[0];
            share *= tone.Share / 0.5;
            int at = (int)(atSeconds * BellRate);
            foreach (var b in bells)
            {
                if (rnd.NextDouble() > share) continue;
                int hits = tone.HitsMin + rnd.Next(tone.HitsMax - tone.HitsMin + 1);
                double t = rnd.NextDouble() * tone.Spread;
                double bp = Math.Max(-1, Math.Min(1, pan + (rnd.NextDouble() - 0.5) * 0.25));   // bells spread a little
                for (int h = 0; h < hits; h++)
                {
                    Strike(lr, at + (int)(t * BellRate), b, amp * (0.25 + 0.75 * rnd.NextDouble()) / (1 + h * 0.7), bp, bright, pitch, rnd);
                    t += tone.GapLo + rnd.NextDouble() * (tone.GapHi - tone.GapLo);
                }
            }
            if (rattle > 0) Rattle(lr, at, amp * (rattle / 0.12) * tone.Rattle * 0.5 * bright, pan, rnd);
        }

        /// <summary>
        /// Sleigh bells shaken in time, as in a Christmas song: a strong "CHING" on each beat as the bells
        /// are shaken down and a lighter "ch" on the way back up, in 16-beat phrases with a short breath
        /// between them. Small human variations in timing and strength keep it from sounding mechanical.
        /// Returns interleaved stereo samples at BellRate.
        /// </summary>
        /// <summary>The soft, low knock of the handle and strap as the bells are shaken down.</summary>
        static void Knock(float[] lr, double atSeconds, double amp, Random rnd)
        {
            int start = (int)(atSeconds * BellRate), frames = lr.Length / 2;
            double f = 170 + rnd.NextDouble() * 60, decay = 0.035;
            for (int i = 0; i < (int)(BellRate * decay * 5) && start + i < frames; i++)
            {
                double t = i / (double)BellRate;
                double v = amp * Math.Min(1, t / 0.002) * Math.Exp(-t / decay) * Math.Sin(2 * Math.PI * f * t);
                if (start + i >= 0) { lr[2 * (start + i)] += (float)v; lr[2 * (start + i) + 1] += (float)v; }
            }
        }

        /// <summary>Seconds per shake, and how loud the lighter back-stroke is (0 = none).</summary>
        public static double BellBeat = 0.5, BellBackStroke = 1.0;   // about 120 shakes a minute

        public static float[] SleighBells(BellTone tone = null)
        {
            tone = tone ?? BellTones[0];
            currentTone = tone; currentAttack = tone.Attack;
            var rnd = new Random(11);
            var bells = MakeBells(rnd, tone);
            double beat = BellBeat;
            const int phrase = 16, rest = 2;   // beats
            int phrases = 5;
            double length = phrases * (phrase + rest) * beat + 0.6;
            var lr = new float[(int)(BellRate * length) * 2];
            Func<double> gauss = () => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            double at = 0.2, drift = 1.0;
            for (int p = 0; p < phrases; p++)
            {
                for (int i = 0; i < phrase; i++)
                {
                    double b = beat * drift;
                    double accent = (i % 4 == 0 ? 1.0 : 0.85) * (0.9 + 0.2 * rnd.NextDouble());
                    // down-stroke: the full jingle, with the soft knock of the handle
                    double down = at + gauss() * 0.006;
                    Shake(lr, down, bells, 0.6 * accent, rnd, 0.9, 0.12, 0, 1, 1);
                    if (tone.Knock > 0) Knock(lr, down, tone.Knock * accent, rnd);
                    // up-stroke: lighter, a little before the half beat
                    if (BellBackStroke > 0)
                        Shake(lr, at + b * (0.48 + gauss() * 0.01), bells, 0.32 * BellBackStroke * (0.85 + 0.3 * rnd.NextDouble()), rnd, 0.55, 0.08, 0, 0.95, 1);
                    // between shakes the bells keep jingling softly as the strap settles
                    if (tone.Shimmer > 0)
                        for (double t = 0.12; t < b; t += 0.05 + rnd.NextDouble() * 0.09)
                            Shake(lr, at + t, bells, tone.Shimmer * (1 - t / b * 0.6), rnd, 0.12, 0, (rnd.NextDouble() - 0.5) * 0.6, 0.85, 1);
                    at += b;
                    drift = Math.Max(0.98, Math.Min(1.02, drift + gauss() * 0.003));   // the tempo wavers very slightly
                }
                at += rest * beat;
            }
            ReverbStereo(lr, BellRate, tone.Room > 0 ? tone.Room : 0.07);
            SoftenHighs(lr, BellRate, tone.Cutoff);
            return lr;
        }

        /// <summary>A gentle two-pole treble roll-off for interleaved stereo (like hearing it from a few metres away).</summary>
        static void SoftenHighs(float[] lr, int rate, double cutoff)
        {
            double a = Math.Exp(-2 * Math.PI * cutoff / rate);
            for (int ch = 0; ch < 2; ch++)
            {
                double y1 = 0, y2 = 0;
                for (int i = ch; i < lr.Length; i += 2)
                {
                    y1 = (1 - a) * lr[i] + a * y1;
                    y2 = (1 - a) * y1 + a * y2;
                    lr[i] = (float)y2;
                }
            }
        }

        /// <summary>Light reverb for interleaved stereo, with slightly different delays per side for width.</summary>
        static void ReverbStereo(float[] lr, int rate, double room = 0.07)
        {
            int frames = lr.Length / 2;
            for (int ch = 0; ch < 2; ch++)
            {
                var x = new float[frames];
                for (int i = 0; i < frames; i++) x[i] = lr[2 * i + ch];
                int[] delays = ch == 0
                    ? new[] { (int)(rate * 0.037), (int)(rate * 0.053), (int)(rate * 0.071), (int)(rate * 0.097) }
                    : new[] { (int)(rate * 0.041), (int)(rate * 0.059), (int)(rate * 0.067), (int)(rate * 0.103) };
                var wet = new float[frames];
                foreach (int d in delays)
                {
                    var line = new float[frames];
                    for (int i = 0; i < frames; i++) line[i] = x[i] + (i >= d ? line[i - d] * 0.45f : 0);
                    for (int i = 0; i < frames; i++) wet[i] += line[i];
                }
                for (int i = 0; i < frames; i++) lr[2 * i + ch] = x[i] * 0.8f + wet[i] * (float)room;
            }
        }

        /// <summary>A light room reverb from a few feedback delays.</summary>
        static void Reverb(float[] buf, int rate = Rate)
        {
            int[] delays = { (int)(rate * 0.037), (int)(rate * 0.053), (int)(rate * 0.071), (int)(rate * 0.097) };
            var wet = new float[buf.Length];
            foreach (int d in delays)
            {
                var line = new float[buf.Length];
                for (int i = 0; i < buf.Length; i++)
                    line[i] = buf[i] + (i >= d ? line[i - d] * 0.42f : 0);
                for (int i = 0; i < buf.Length; i++) wet[i] += line[i];
            }
            for (int i = 0; i < buf.Length; i++) buf[i] = buf[i] * 0.8f + wet[i] * 0.06f;
        }

        static float[] Trim(float[] buf, int len)
        {
            len = Math.Min(buf.Length, len + Rate * 2);
            var o = new float[len];
            Array.Copy(buf, o, len);
            return o;
        }

        /// <summary>16-bit mono WAV, normalized and scaled to the volume (0..1), with short fades at the ends.</summary>
        public static byte[] ToWav(float[] samples, double volume, int rate = Rate, int channels = 1)
        {
            float peak = 1e-6f;
            foreach (var s in samples) peak = Math.Max(peak, Math.Abs(s));
            double scale = volume * 0.9 / peak;
            int fade = rate / 20 * channels;
            using (var ms = new MemoryStream(44 + samples.Length * 2))
            using (var w = new BinaryWriter(ms))
            {
                w.Write("RIFF".ToCharArray()); w.Write(36 + samples.Length * 2); w.Write("WAVE".ToCharArray());
                w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)channels);
                w.Write(rate); w.Write(rate * 2 * channels); w.Write((short)(2 * channels)); w.Write((short)16);
                w.Write("data".ToCharArray()); w.Write(samples.Length * 2);
                for (int i = 0; i < samples.Length; i++)
                {
                    double env = Math.Min(1, Math.Min(i / (double)fade, (samples.Length - 1 - i) / (double)fade));
                    double v = samples[i] * scale * env;
                    w.Write((short)Math.Max(-32767, Math.Min(32767, v * 32767)));
                }
                w.Flush();
                return ms.ToArray();
            }
        }
    }
}
