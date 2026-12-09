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

        /// <summary>One small bell on the strap: a few inharmonic ringing modes.</summary>
        sealed class Bell { public double[] Freq, Decay, Amp; }

        static Bell[] MakeBells(Random rnd, int count)
        {
            var bells = new Bell[count];
            double[] ratios = { 1.0, 1.52, 2.11, 2.73, 3.36 };
            for (int i = 0; i < count; i++)
            {
                double f0 = 2400 + rnd.NextDouble() * 2600;          // each bell a little different
                var b = new Bell { Freq = new double[ratios.Length], Decay = new double[ratios.Length], Amp = new double[ratios.Length] };
                for (int k = 0; k < ratios.Length; k++)
                {
                    b.Freq[k] = Math.Min(19000, f0 * (ratios[k] + (rnd.NextDouble() - 0.5) * 0.06));
                    b.Decay[k] = (0.16 + rnd.NextDouble() * 0.22) / (1 + k * 0.55);   // upper modes die faster
                    b.Amp[k] = 1.0 / (1 + k * 0.6);
                }
                bells[i] = b;
            }
            return bells;
        }

        /// <summary>Strike one bell: damped sine modes, computed with a rotating phasor (no per-sample sin).</summary>
        static void Strike(float[] buf, int start, Bell b, double amp, Random rnd)
        {
            for (int k = 0; k < b.Freq.Length; k++)
            {
                double w = 2 * Math.PI * b.Freq[k] / BellRate;
                double damp = Math.Exp(-1.0 / (b.Decay[k] * BellRate));
                double cr = Math.Cos(w) * damp, ci = Math.Sin(w) * damp;
                double phase = rnd.NextDouble() * 2 * Math.PI;
                double re = Math.Cos(phase), im = Math.Sin(phase);
                double a = amp * b.Amp[k];
                int len = (int)(b.Decay[k] * BellRate * 6);
                for (int i = 0; i < len && start + i < buf.Length; i++)
                {
                    if (start + i >= 0) buf[start + i] += (float)(a * im);
                    double nr = re * cr - im * ci;
                    im = re * ci + im * cr;
                    re = nr;
                }
            }
        }

        /// <summary>The metallic "chh" of the pellets and bells knocking together: bright, short noise.</summary>
        static void Rattle(float[] buf, int start, double amp, Random rnd)
        {
            int len = (int)(BellRate * 0.09);
            double prevIn = 0, hp = 0;
            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                double t = i / (double)BellRate;
                double env = Math.Min(1, t / 0.001) * Math.Exp(-t / 0.022);
                double n = rnd.NextDouble() * 2 - 1;
                hp = 0.82 * (hp + n - prevIn);   // simple high-pass: keep the hiss, drop the rumble
                prevIn = n;
                if (start + i >= 0) buf[start + i] += (float)(amp * env * hp);
            }
        }

        /// <summary>One shake of the strap: every bell rattles once to three times within a few tens of milliseconds.</summary>
        static void Shake(float[] buf, double atSeconds, Bell[] bells, double amp, Random rnd)
        {
            int at = (int)(atSeconds * BellRate);
            foreach (var b in bells)
            {
                int hits = 1 + rnd.Next(3);
                double t = rnd.NextDouble() * 0.025;
                for (int h = 0; h < hits; h++)
                {
                    Strike(buf, at + (int)(t * BellRate), b, amp * (0.25 + 0.75 * rnd.NextDouble()) / (1 + h * 0.8), rnd);
                    t += 0.008 + rnd.NextDouble() * 0.02;
                }
            }
            Rattle(buf, at, amp * 0.9, rnd);
        }

        public static float[] SleighBells()
        {
            var rnd = new Random(7);
            var bells = MakeBells(rnd, 12);
            const double length = 40;
            var buf = new float[(int)(BellRate * length)];
            // the classic "jing-a-ling" pattern in eighth notes (0 = rest)
            double[] pattern = { 1.0, 0.45, 0.8, 0.45, 1.0, 0.55, 0.85, 0 };
            double at = 0.8;
            while (at < length - 7)
            {
                double eighth = 0.23 + rnd.NextDouble() * 0.04;
                int bars = 2 + rnd.Next(3);
                for (int bar = 0; bar < bars; bar++)
                    for (int i = 0; i < pattern.Length; i++)
                    {
                        if (pattern[i] > 0) Shake(buf, at + (rnd.NextDouble() - 0.5) * 0.012, bells, pattern[i] * 0.5, rnd);
                        at += eighth;
                    }
                if (rnd.NextDouble() < 0.45)
                {
                    // a shimmering roll: quick small shakes that swell and fade
                    int n = 14;
                    for (int i = 0; i < n; i++)
                    {
                        double swell = Math.Sin(Math.PI * (i + 0.5) / n);
                        Shake(buf, at + i * 0.075, bells, 0.18 + 0.32 * swell, rnd);
                    }
                    at += n * 0.075;
                }
                at += 3 + rnd.NextDouble() * 3.5;   // quiet pause before the next jingle
            }
            Reverb(buf, BellRate);
            return buf;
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
        public static byte[] ToWav(float[] samples, double volume, int rate = Rate)
        {
            float peak = 1e-6f;
            foreach (var s in samples) peak = Math.Max(peak, Math.Abs(s));
            double scale = volume * 0.9 / peak;
            int fade = rate / 20;
            using (var ms = new MemoryStream(44 + samples.Length * 2))
            using (var w = new BinaryWriter(ms))
            {
                w.Write("RIFF".ToCharArray()); w.Write(36 + samples.Length * 2); w.Write("WAVE".ToCharArray());
                w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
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
