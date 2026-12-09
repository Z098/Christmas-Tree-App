using System;
using System.Collections.Generic;
using SkiaSharp;

namespace ChristmasTree
{
    /// <summary>One small cluster of needles on a branch.</summary>
    sealed class Tuft
    {
        public Vec P, N;      // position and outward direction
        public double AO;     // 0 = deep inside the tree (dark), 1 = branch tip (fully lit)
        public byte Hue, Shape;
        public double Scale;
    }

    sealed partial class TreeRenderer
    {
        readonly List<Tuft> tufts = new List<Tuft>();
        public int TuftCount { get { return tufts.Count; } }

        const double FoliageBottom = 0.48, FoliageTop = 3.5;
        const double TuftWorldSize = 0.15;

        // Foliage greens: fir, blue-green spruce, yellow-green new growth
        static readonly SKColor[] TuftHues =
        {
            new SKColor(36, 84, 46), new SKColor(30, 74, 60), new SKColor(72, 112, 50),
        };
        const int Shapes = 6, Levels = 14;

        static double RealProfile(double y)
        {
            double t = (FoliageTop - y) / (FoliageTop - FoliageBottom);
            if (t <= 0) return 0;
            if (t > 1) t = 1;
            return 1.5 * Math.Pow(t, 1.05) * (1 + 0.06 * Math.Sin(t * Math.PI));
        }

        void BuildRealistic()
        {
            var rr = new Random(2026);

            // Dark inner core so the background never shows through the middle of the tree.
            const int seg = 16, bands = 6;
            var ring = new Vec[bands + 1][];
            for (int b = 0; b <= bands; b++)
            {
                double y = FoliageBottom - 0.02 + (FoliageTop - 0.15 - FoliageBottom) * b / bands;
                double r = RealProfile(y) * 0.6;
                ring[b] = new Vec[seg];
                for (int i = 0; i < seg; i++)
                {
                    double a = 2 * Math.PI * (i + 0.5 * b) / seg;
                    ring[b][i] = P(r * Math.Cos(a), y, r * Math.Sin(a));
                }
            }
            for (int b = 0; b < bands; b++)
                for (int i = 0; i < seg; i++)
                {
                    int j = (i + 1) % seg;
                    var axis = P(0, (ring[b][i].Y + ring[b + 1][i].Y) / 2, 0);
                    Tri(ring[b][i], ring[b][j], ring[b + 1][j], axis, "#0E2A16");
                    Tri(ring[b][i], ring[b + 1][j], ring[b + 1][i], axis, "#0E2A16");
                }
            var apex = P(0, FoliageTop - 0.05, 0);
            for (int i = 0; i < seg; i++)
                Tri(ring[bands][i], ring[bands][(i + 1) % seg], apex, P(0, FoliageTop - 0.4, 0), "#0E2A16");

            // Branch whorls
            var branchPoints = new List<Vec[]>(); // (point, outward) pairs near tips, for decorations
            int level = 0;
            for (double y0 = FoliageBottom + 0.04; y0 < FoliageTop - 0.12; y0 += 0.105, level++)
            {
                double R = RealProfile(y0);
                int k = (int)Math.Round(4 + 6 * R / 1.5);
                double offset = rr.NextDouble() * Math.PI * 2;
                for (int bI = 0; bI < k; bI++)
                {
                    double a = offset + bI * 2 * Math.PI / k + (rr.NextDouble() - 0.5) * 0.5;
                    double L = R * (0.82 + rr.NextDouble() * 0.32);
                    double yb = y0 + (rr.NextDouble() - 0.5) * 0.06;
                    Vec dir = new Vec(Math.Cos(a), 0, Math.Sin(a));
                    Vec side = new Vec(-Math.Sin(a), 0, Math.Cos(a));
                    double step = 0.085;
                    int n = Math.Max(2, (int)(L / step));
                    for (int i = 1; i <= n; i++)
                    {
                        double s = i / (double)n;
                        double rad = s * L + 0.05;
                        double y = yb + L * (0.22 * s - 0.32 * s * s);   // rises a little, then the tip droops
                        Vec c = dir * rad + new Vec(0, y, 0);
                        Vec nrm = (dir * 0.85 + new Vec(0, 0.35 + 0.2 * s, 0)).Norm();
                        double ao = 0.3 + 0.7 * Math.Pow(s, 0.8);
                        byte hue = (byte)(s > 0.82 && rr.NextDouble() < 0.6 ? 2 : rr.Next(2));
                        AddTuft(c, nrm, ao, hue, 1.0, rr);
                        // side twigs make the branch a broad, flat frond
                        double width = 0.06 + 0.16 * s * (1.1 - s);
                        if (width > 0.07)
                        {
                            AddTuft(c + side * width + new Vec(0, -0.02, 0), (nrm + side * 0.4).Norm(), ao * 0.95, hue, 0.9, rr);
                            AddTuft(c - side * width + new Vec(0, -0.02, 0), (nrm - side * 0.4).Norm(), ao * 0.95, hue, 0.9, rr);
                        }
                        if (s > 0.55) branchPoints.Add(new[] { c, nrm });
                    }
                }
            }
            // leader at the very top
            for (double y = FoliageTop - 0.14; y < FoliageTop + 0.05; y += 0.05)
                AddTuft(P(0, y, 0), new Vec(0, 1, 0), 0.9, 2, 0.8, rr);

            // Ornaments hang just below branch points near the tips
            string[] colors = { "#C62828", "#D4A017", "#1E5FB3", "#D8D8D8", "#7B1FA2", "#B71C1C", "#C9A227" };
            for (int i = 0; i < 46; i++)
            {
                var bp = branchPoints[rr.Next(branchPoints.Count)];
                double radius = 0.055 + rr.NextDouble() * 0.035;
                if (bp[0].Y < 0.55) { i--; continue; }
                Vec pos = bp[0] + bp[1] * 0.12 + new Vec(0, -radius - 0.04, 0);
                sprites.Add(new Sprite { P = pos, Radius = radius, Color = Hex(colors[i % colors.Length]), Kind = SpriteKind.Ornament, Cap = true });
            }

            // Lights sit on branches all over the outside
            string[] lightColors = { "#FF3B3B", "#FFE14D", "#4DA6FF", "#FF6BEB", "#6BFFB0", "#FFA43B" };
            for (int i = 0; i < 130; i++)
            {
                var bp = branchPoints[rr.Next(branchPoints.Count)];
                sprites.Add(new Sprite
                {
                    P = bp[0] + bp[1] * 0.11,
                    Radius = 0.034,
                    Color = Hex(lightColors[i % lightColors.Length]),
                    Kind = SpriteKind.Bulb,
                    Phase = rr.NextDouble() * Math.PI * 2,
                    Speed = 1.5 + rr.NextDouble() * 3.5,
                });
            }
        }

        void AddTuft(Vec p, Vec n, double ao, byte hue, double scale, Random rr)
        {
            var j = new Vec((rr.NextDouble() - 0.5) * 0.03, (rr.NextDouble() - 0.5) * 0.03, (rr.NextDouble() - 0.5) * 0.03);
            tufts.Add(new Tuft { P = p + j, N = n, AO = ao, Hue = hue, Shape = (byte)rr.Next(Shapes), Scale = scale * (0.85 + rr.NextDouble() * 0.3) });
        }

        // ---------- per-frame ----------
        void AddTufts(double ca, double sa, double cp, double sp, double focal, double cx, double cy)
        {
            Vec toLightKey = KeyDir * -1, toLightFill = FillDir * -1;
            foreach (var t in tufts)
            {
                Vec p = t.P.RotY(ca, sa), n = t.N.RotY(ca, sa);
                Vec toEye = (Eye - p).Norm();
                double facing = Vec.Dot(n, toEye);
                if (facing < -0.35) continue; // hidden behind the inner core anyway

                Vec d = p - Eye;
                double y = d.Y * cp - d.Z * sp, depth = -(d.Y * sp + d.Z * cp);

                double kd = Math.Max(0, Vec.Dot(n, toLightKey)), fd = Math.Max(0, Vec.Dot(n, toLightFill));
                double light = t.AO * t.AO * (0.38 + 0.95 * kd + 0.3 * fd) * (0.75 + 0.25 * Math.Max(0, facing));
                int lvl = (int)Math.Round((light - 0.15) / 1.25 * (Levels - 1));
                lvl = Math.Max(0, Math.Min(Levels - 1, lvl));

                int px = (int)Math.Round(focal * TuftWorldSize * t.Scale / depth);
                var it = new Item
                {
                    Img = TuftImage(t.Shape, t.Hue, lvl, Math.Max(3, px)),
                    P0 = new SKPoint((float)(cx + focal * d.X / depth), (float)(cy - focal * y / depth)),
                    Depth = depth,
                };
                items.Add(it);
            }
        }

        // ---------- needle sprites, cached ----------
        readonly Dictionary<int, SKImage> tuftCache = new Dictionary<int, SKImage>();

        void ClearTuftCache()
        {
            foreach (var b in tuftCache.Values) b.Dispose();
            tuftCache.Clear();
        }

        SKImage TuftImage(int shape, int hue, int level, int size)
        {
            int key = ((shape * 3 + hue) * Levels + level) * 256 + Math.Min(size, 255);
            SKImage img;
            if (tuftCache.TryGetValue(key, out img)) return img;
            if (tuftCache.Count > 6000) ClearTuftCache();
            img = DrawTuft(shape, hue, level, size);
            tuftCache[key] = img;
            return img;
        }

        static SKImage DrawTuft(int shape, int hue, int level, int size)
        {
            int dim = size + 2;
            var rnd = new Random(shape * 977 + 13);
            double f = 0.18 + level * (1.25 / (Levels - 1));
            SKColor baseC = TuftHues[hue];
            Func<double, double, SKColor> shade = (mul, alpha) => new SKColor(
                (byte)Math.Max(0, Math.Min(255, baseC.Red * f * mul)),
                (byte)Math.Max(0, Math.Min(255, baseC.Green * f * mul)),
                (byte)Math.Max(0, Math.Min(255, baseC.Blue * f * mul)),
                (byte)Math.Max(0, Math.Min(255, 255 * alpha)));

            var info = new SKImageInfo(dim, dim, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (var surface = SKSurface.Create(info))
            using (var paint = new SKPaint { IsAntialias = true })
            {
                var g = surface.Canvas;
                g.Clear(SKColors.Transparent);
                float c = dim / 2f, half = size / 2f;
                // the twig runs along a drooping direction; needles splay off both sides of it
                double twig = Math.PI * (0.15 + 0.7 * rnd.NextDouble()) + (shape % 2 == 0 ? 0 : Math.PI);
                float tx = (float)Math.Cos(twig), ty = (float)Math.Sin(twig);
                float width = Math.Max(0.9f, size / 13f);

                // soft dark body so tufts read as a dense mass
                paint.Style = SKPaintStyle.Fill;
                paint.Color = shade(0.45, 0.7);
                g.DrawCircle(c, c, half * 0.35f, paint);

                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = width;
                paint.StrokeCap = SKStrokeCap.Round;
                int needles = 9 + size / 2;
                for (int i = 0; i < needles; i++)
                {
                    double along = rnd.NextDouble() * 2 - 1;
                    float bx = c + tx * (float)along * half * 0.6f, by = c + ty * (float)along * half * 0.6f;
                    double sideSign = rnd.NextDouble() < 0.5 ? -1 : 1;
                    double ang = twig + sideSign * (0.6 + rnd.NextDouble() * 0.7) + along * 0.3;
                    double len = half * (0.45 + rnd.NextDouble() * 0.5);
                    float ex = bx + (float)(Math.Cos(ang) * len), ey = by + (float)(Math.Sin(ang) * len);
                    double mul = 0.8 + rnd.NextDouble() * 0.5;
                    paint.Color = shade(mul, 1.0);
                    g.DrawLine(bx, by, ex, ey, paint);
                }
                return surface.Snapshot();
            }
        }
    }
}
