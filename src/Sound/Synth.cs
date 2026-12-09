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

        /// <summary>One sleigh-bell "shake": a burst of tiny high, metallic grains.</summary>
        static void SleighShake(float[] buf, int start, Random rnd, double amp)
        {
            int grains = 5 + rnd.Next(4);
            for (int gI = 0; gI < grains; gI++)
            {
                int g0 = start + (int)(Rate * rnd.NextDouble() * 0.07);
                double decay = 0.03 + rnd.NextDouble() * 0.08;
                double ga = amp * (0.4 + 0.6 * rnd.NextDouble());
                var f = new double[5];
                for (int k = 0; k < f.Length; k++) f[k] = 2600 + rnd.NextDouble() * 5200;
                int len = (int)(Rate * decay * 5);
                for (int i = 0; i < len && g0 + i < buf.Length; i++)
                {
                    double t = i / (double)Rate;
                    double env = Math.Min(1, t / 0.0015) * Math.Exp(-t / decay);
                    double s = 0;
                    for (int k = 0; k < f.Length; k++) s += Math.Sin(2 * Math.PI * f[k] * t + k);
                    buf[g0 + i] += (float)(ga * env * s / f.Length);
                }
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

        public static float[] SleighBells()
        {
            var rnd = new Random(7);
            const double length = 40;
            var buf = new float[(int)(Rate * length)];
            double at = 1.0;
            while (at < length - 6)
            {
                // a few bars of gentle, slightly uneven shaking, then a quiet pause
                int shakes = 8 + rnd.Next(9);
                double beat = 0.24 + rnd.NextDouble() * 0.06;
                for (int s = 0; s < shakes; s++)
                {
                    double accent = s % 2 == 0 ? 0.55 : 0.35;
                    SleighShake(buf, (int)((at + s * beat + rnd.NextDouble() * 0.015) * Rate), rnd, accent);
                }
                at += shakes * beat;
                if (rnd.NextDouble() < 0.5)   // sometimes a soft high chime
                    MusicBoxNote(buf, (int)((at + 0.4) * Rate), Freq(rnd.NextDouble() < 0.5 ? "E6" : "G6"), 0.25);
                at += 3 + rnd.NextDouble() * 4;
            }
            Reverb(buf);
            return buf;
        }

        /// <summary>A light room reverb from a few feedback delays.</summary>
        static void Reverb(float[] buf)
        {
            int[] delays = { (int)(Rate * 0.037), (int)(Rate * 0.053), (int)(Rate * 0.071), (int)(Rate * 0.097) };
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
        public static byte[] ToWav(float[] samples, double volume)
        {
            float peak = 1e-6f;
            foreach (var s in samples) peak = Math.Max(peak, Math.Abs(s));
            double scale = volume * 0.9 / peak;
            int fade = Rate / 20;
            using (var ms = new MemoryStream(44 + samples.Length * 2))
            using (var w = new BinaryWriter(ms))
            {
                w.Write("RIFF".ToCharArray()); w.Write(36 + samples.Length * 2); w.Write("WAVE".ToCharArray());
                w.Write("fmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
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
