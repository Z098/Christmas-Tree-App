using System;
using System.Collections.Generic;
using SkiaSharp;

namespace ChristmasTree
{
    struct Vec
    {
        public double X, Y, Z;
        public Vec(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static Vec operator +(Vec a, Vec b) { return new Vec(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static Vec operator -(Vec a, Vec b) { return new Vec(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static Vec operator *(Vec a, double s) { return new Vec(a.X * s, a.Y * s, a.Z * s); }
        public static double Dot(Vec a, Vec b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        public static Vec Cross(Vec a, Vec b) { return new Vec(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        public Vec Norm() { double l = Math.Sqrt(X * X + Y * Y + Z * Z); return l > 0 ? new Vec(X / l, Y / l, Z / l) : this; }
        public Vec RotY(double c, double s) { return new Vec(X * c + Z * s, Y, -X * s + Z * c); }
    }

    sealed class Face
    {
        public Vec A, B, C, N;
        public double R, G, B_, Spec, ER, EG, EB;
    }

    enum SpriteKind { Ornament, Bulb, StarGlow }

    sealed class Sprite
    {
        public Vec P;
        public double Radius;
        public SKColor Color;
        public SpriteKind Kind;
        public bool Cap;
        public double Phase, Speed;
    }

    sealed class Flake { public double X, Y, Speed, Size, Phase; }

    /// <summary>A small software 3D renderer for the tree, drawn with SkiaSharp.</summary>
    sealed partial class TreeRenderer : IDisposable
    {
        // lists the Build* methods currently add to
        List<Face> faces = new List<Face>();
        List<Sprite> sprites = new List<Sprite>();
        // finished scenes for each style
        readonly List<Face> lowFaces, realFaces;
        readonly List<Sprite> lowSprites, realSprites;
        readonly List<Flake> flakes = new List<Flake>();
        readonly Random rnd = new Random(12);

        /// <summary>True = realistic fir with needles; false = the classic low-poly tree.</summary>
        public bool Realistic = true;
        /// <summary>0 = multicolor, 1 = rainbow, 2 = warm white, 3 = white.</summary>
        public int LightMode;
        /// <summary>0 = steady (no flashing), 1 = gentle glow, 2 = twinkle.</summary>
        public int LightEffect = 2;
        public bool LightsAnimate { get { return LightMode == 1 || LightEffect != 0; } }

        // camera
        static readonly Vec Eye = new Vec(0, 2.5, 7.8);
        static readonly double Pitch = Math.Atan2(0.75, 7.8);

        /// <summary>
        /// The scene's bounds as seen by the camera, in projected units (x/depth, y/depth):
        /// minX, maxX, minY, maxY. Covers the snow base at every rotation and the top of the star.
        /// </summary>
        static readonly double[] Extent = ComputeExtent();

        static double[] ComputeExtent()
        {
            double cp = Math.Cos(Pitch), sp = Math.Sin(Pitch);
            var pts = new List<Vec>();
            for (int i = 0; i < 72; i++)
            {
                double a = 2 * Math.PI * i / 72;
                pts.Add(new Vec(1.84 * Math.Cos(a), -0.09, 1.84 * Math.Sin(a)));   // rim of the snow
                pts.Add(new Vec(1.60 * Math.Cos(a), 0.45, 1.60 * Math.Sin(a)));    // widest branch tips
            }
            pts.Add(new Vec(0, 3.98, 0));                                            // star tip
            double[] e = { double.MaxValue, double.MinValue, double.MaxValue, double.MinValue };
            foreach (var v in pts)
            {
                Vec d = v - Eye;
                double y = d.Y * cp - d.Z * sp, depth = -(d.Y * sp + d.Z * cp);
                double px = d.X / depth, py = y / depth;
                e[0] = Math.Min(e[0], px); e[1] = Math.Max(e[1], px);
                e[2] = Math.Min(e[2], py); e[3] = Math.Max(e[3], py);
            }
            return e;
        }

        // lights (direction the light travels, color)
        static readonly Vec KeyDir = new Vec(-0.6, -0.5, -1).Norm();
        static readonly Vec FillDir = new Vec(0.9, -0.2, 0.4).Norm();
        static readonly double[] Ambient = { 0.34, 0.34, 0.37 };
        static readonly double[] KeyCol = { 1.0, 0.97, 0.90 };
        static readonly double[] FillCol = { 0.35, 0.39, 0.59 };

        static readonly double[][] Tiers =
        {
            new[] { 0.35, 1.55, 1.35, 10 },
            new[] { 1.15, 1.35, 1.05, 9 },
            new[] { 1.85, 1.15, 0.78, 8 },
            new[] { 2.50, 1.00, 0.50, 7 },
        };

        public TreeRenderer()
        {
            // low-poly style
            BuildTree();
            BuildTrunkAndSnow();
            BuildPresents();
            BuildOrnaments();
            BuildLights();
            BuildStar();
            lowFaces = faces; lowSprites = sprites;

            // realistic style
            faces = new List<Face>(); sprites = new List<Sprite>();
            BuildRealistic();
            BuildTrunkAndSnow();
            BuildPresents();
            BuildStar();
            realFaces = faces; realSprites = sprites;

            for (int i = 0; i < 70; i++)
                flakes.Add(new Flake { X = rnd.NextDouble(), Y = rnd.NextDouble(), Speed = 0.04 + rnd.NextDouble() * 0.07, Size = 1 + rnd.NextDouble() * 2.2, Phase = rnd.NextDouble() * 6.28 });
        }

        // ---------------- scene construction ----------------
        static Vec P(double x, double y, double z) { return new Vec(x, y, z); }
        static SKColor Hex(string h) { return SKColor.Parse(h); }

        void Tri(Vec a, Vec b, Vec c, Vec reference, string hex, double spec = 0, string emissive = null)
        {
            Vec n = Vec.Cross(b - a, c - a).Norm();
            Vec centroid = (a + b + c) * (1.0 / 3);
            if (Vec.Dot(n, centroid - reference) < 0) { var t = b; b = c; c = t; n = n * -1; }
            SKColor col = Hex(hex);
            var f = new Face { A = a, B = b, C = c, N = n, R = col.Red / 255.0, G = col.Green / 255.0, B_ = col.Blue / 255.0, Spec = spec };
            if (emissive != null) { SKColor e = Hex(emissive); f.ER = e.Red / 255.0; f.EG = e.Green / 255.0; f.EB = e.Blue / 255.0; }
            faces.Add(f);
        }

        void Box(double cx, double by, double cz, double sx, double sy, double sz, string hex, double spec)
        {
            var c = new Vec[8];
            for (int dy = 0; dy < 2; dy++)
                for (int dz = 0; dz < 2; dz++)
                    for (int dx = 0; dx < 2; dx++)
                        c[dx + 2 * dz + 4 * dy] = P(cx + (dx - 0.5) * sx, by + dy * sy, cz + (dz - 0.5) * sz);
            var ctr = P(cx, by + sy / 2, cz);
            int[][] quads = { new[] { 0, 1, 3, 2 }, new[] { 4, 5, 7, 6 }, new[] { 0, 1, 5, 4 }, new[] { 2, 3, 7, 6 }, new[] { 0, 2, 6, 4 }, new[] { 1, 3, 7, 5 } };
            foreach (var q in quads)
            {
                Tri(c[q[0]], c[q[1]], c[q[2]], ctr, hex, spec);
                Tri(c[q[0]], c[q[2]], c[q[3]], ctr, hex, spec);
            }
        }

        static double Profile(double y)
        {
            double best = 0;
            foreach (var t in Tiers)
                if (y >= t[0] && y <= t[0] + t[1])
                    best = Math.Max(best, t[2] * (1 - (y - t[0]) / t[1]));
            return best;
        }

        void BuildTree()
        {
            for (int ti = 0; ti < Tiers.Length; ti++)
            {
                var t = Tiers[ti];
                double y0 = t[0], h = t[1], r = t[2]; int n = (int)t[3];
                bool last = ti == Tiers.Length - 1;
                // lower tiers stop just inside the tier above, so no long faces poke through it
                double yTop = last ? y0 + h : Tiers[ti + 1][0] + 0.22;
                const int bands = 3;
                var rings = new Vec[bands + 1][];
                for (int b = 0; b <= bands; b++)
                {
                    double f = b / (double)bands;
                    double yb = y0 + (yTop - y0) * f;
                    double baseR = r * (1 - (yb - y0) / h);
                    double jag = (1 - f) * 0.24;
                    rings[b] = new Vec[2 * n];
                    for (int i = 0; i < 2 * n; i++)
                    {
                        double a = Math.PI * i / n + b * 0.12;
                        bool tip = i % 2 == 0;
                        double rr = baseR * (tip ? 1 : 1 - jag);
                        double yy = yb + (b == 0 ? (tip ? -0.08 : 0.07) : (tip ? -0.03 : 0.02));
                        rings[b][i] = P(rr * Math.Cos(a), yy, rr * Math.Sin(a));
                    }
                }
                string[] shades = { "#1F6B31", "#2E8A42", "#237537", "#33934A" };
                for (int b = 0; b < bands; b++)
                {
                    for (int i = 0; i < 2 * n; i++)
                    {
                        int j = (i + 1) % (2 * n);
                        Vec q0 = rings[b][i], q1 = rings[b][j], q2 = rings[b + 1][j], q3 = rings[b + 1][i];
                        var axis = P(0, (q0.Y + q1.Y + q2.Y + q3.Y) / 4, 0);
                        string col = shades[(i % 2) + 2 * (b % 2)];
                        Tri(q0, q1, q2, axis, col);
                        Tri(q0, q2, q3, axis, col);
                    }
                }
                var under = P(0, y0 + h * 0.3, 0);
                var above = P(0, y0 + h, 0);
                for (int i = 0; i < 2 * n; i++)
                    Tri(under, rings[0][i], rings[0][(i + 1) % (2 * n)], above, "#174F25");
            }
        }

        void BuildTrunkAndSnow()
        {
            const int seg = 12;
            for (int i = 0; i < seg; i++)
            {
                double a1 = 2 * Math.PI * i / seg, a2 = 2 * Math.PI * (i + 1) / seg;
                var b1 = P(0.22 * Math.Cos(a1), -0.05, 0.22 * Math.Sin(a1)); var b2 = P(0.22 * Math.Cos(a2), -0.05, 0.22 * Math.Sin(a2));
                var t1 = P(0.20 * Math.Cos(a1), 0.6, 0.20 * Math.Sin(a1)); var t2 = P(0.20 * Math.Cos(a2), 0.6, 0.20 * Math.Sin(a2));
                var axis = P(0, 0.3, 0);
                Tri(b1, b2, t2, axis, "#5B3A1E"); Tri(b1, t2, t1, axis, "#5B3A1E");
            }

            const int ss = 28;
            var top = P(0, 0.06, 0); var below = P(0, -1, 0);
            for (int i = 0; i < ss; i++)
            {
                double a1 = 2 * Math.PI * i / ss, a2 = 2 * Math.PI * (i + 1) / ss;
                double r1 = i % ss == 0 ? 1.75 : 1.75 + 0.08 * Math.Sin(i * 2.3);
                double r2 = (i + 1) % ss == 0 ? 1.75 : 1.75 + 0.08 * Math.Sin((i + 1) * 2.3);
                Tri(top, P(r1 * Math.Cos(a1), -0.08, r1 * Math.Sin(a1)), P(r2 * Math.Cos(a2), -0.08, r2 * Math.Sin(a2)), below, "#F2F6FF", 0.25);
            }
        }

        void BuildPresents()
        {
            object[][] presents =
            {
                new object[] { 1.25, 0.55, 0.42, 0.36, 0.42, "#C62828", "#FFD54F" },
                new object[] { -1.2, 0.6, 0.36, 0.30, 0.36, "#1565C0", "#ECEFF1" },
                new object[] { 0.15, 1.35, 0.30, 0.26, 0.30, "#6A1B9A", "#FFD54F" },
                new object[] { -0.6, -1.25, 0.40, 0.32, 0.34, "#2E7D32", "#E53935" },
                new object[] { 0.9, -0.95, 0.28, 0.40, 0.28, "#F9A825", "#C62828" },
            };
            foreach (var p in presents)
            {
                double x = (double)p[0], z = (double)p[1], sx = (double)p[2], sy = (double)p[3], sz = (double)p[4];
                string box = (string)p[5], rib = (string)p[6];
                Box(x, -0.04, z, sx, sy, sz, box, 0.15);
                Box(x, -0.045, z, sx * 1.03, sy * 1.03 + 0.01, sz * 0.2, rib, 0.4);
                Box(x, -0.045, z, sx * 0.2, sy * 1.03 + 0.01, sz * 1.03, rib, 0.4);
                double top = -0.04 + sy + 0.035;
                sprites.Add(new Sprite { P = P(x - 0.045, top, z), Radius = 0.045, Color = Hex(rib), Kind = SpriteKind.Ornament });
                sprites.Add(new Sprite { P = P(x + 0.045, top, z), Radius = 0.045, Color = Hex(rib), Kind = SpriteKind.Ornament });
            }
        }

        void BuildOrnaments()
        {
            string[] colors = { "#D32F2F", "#FFC107", "#1E88E5", "#E0E0E0", "#8E24AA", "#E64A19" };
            int k = 0;
            foreach (var t in Tiers)
            {
                double y0 = t[0], h = t[1], r = t[2]; int n = (int)t[3];
                for (int i = 0; i < n; i += 2)
                {
                    double a = 2 * Math.PI * i / n;
                    sprites.Add(new Sprite { P = P(r * 0.97 * Math.Cos(a), y0 - 0.18, r * 0.97 * Math.Sin(a)), Radius = 0.085, Color = Hex(colors[k++ % colors.Length]), Kind = SpriteKind.Ornament });
                }
                for (int j = 0; j < 4; j++)
                {
                    double a = rnd.NextDouble() * 2 * Math.PI;
                    double f = 0.35 + rnd.NextDouble() * 0.4;
                    double yy = y0 + h * (1 - f) + 0.05, rr = r * f * 0.92 + 0.06;
                    sprites.Add(new Sprite { P = P(rr * Math.Cos(a), yy, rr * Math.Sin(a)), Radius = 0.07, Color = Hex(colors[k++ % colors.Length]), Kind = SpriteKind.Ornament });
                }
            }
        }

        void BuildLights()
        {
            string[] colors = { "#FF3B3B", "#FFE14D", "#4DA6FF", "#FF6BEB", "#6BFFB0", "#FFA43B" };
            const int count = 70;
            for (int i = 0; i < count; i++)
            {
                double s = i / (double)(count - 1);
                double y = 0.4 + s * 2.95, ang = s * 2 * Math.PI * 5.0;
                double rr = Profile(y) * 0.88 + 0.05;
                sprites.Add(new Sprite
                {
                    P = P(rr * Math.Cos(ang), y, rr * Math.Sin(ang)),
                    Radius = 0.05,
                    Color = Hex(colors[i % colors.Length]),
                    Kind = SpriteKind.Bulb,
                    Phase = rnd.NextDouble() * Math.PI * 2,
                    Speed = 2.0 + rnd.NextDouble() * 4.0,
                });
            }
        }

        void BuildStar()
        {
            const double cy = 3.62;
            var front = P(0, cy, 0.07); var back = P(0, cy, -0.07); var center = P(0, cy, 0);
            var pts = new Vec[10];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI * i / 5, r = i % 2 == 0 ? 0.3 : 0.13;
                pts[i] = P(r * Math.Sin(a), cy + r * Math.Cos(a), 0);
            }
            for (int i = 0; i < 10; i++)
            {
                Tri(front, pts[i], pts[(i + 1) % 10], center, "#FFC928", 0.35, "#6A4A00");
                Tri(back, pts[i], pts[(i + 1) % 10], center, "#FFC928", 0.35, "#6A4A00");
            }
            sprites.Add(new Sprite { P = center, Radius = 0.55, Color = new SKColor(255, 220, 110), Kind = SpriteKind.StarGlow, Speed = 1.3 });
        }

        // ---------------- rendering ----------------
        struct Item
        {
            public double Depth;
            public Face Face;
            public Sprite Sprite;
            public SKPoint P0, P1, P2;
            public SKColor Col;
            public float Radius;
            public SKImage Img;
        }

        readonly List<Item> items = new List<Item>(8192);
        readonly SKPaint fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        // faces are drawn filled and outlined in the same color, which hides anti-aliasing seams between them
        readonly SKPaint facePaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = 1f, StrokeJoin = SKStrokeJoin.Round };
        readonly SKPaint line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
        readonly SKPath triPath = new SKPath();

        static byte Clamp255(double v) { return (byte)(v <= 0 ? 0 : v >= 1 ? 255 : (int)(v * 255 + 0.5)); }

        /// <param name="angleDeg">Tree rotation around its vertical axis.</param>
        /// <param name="time">Seconds, drives the lights and snow.</param>
        public void Render(SKCanvas g, int w, int h, double angleDeg, double time, bool snow)
        {
            double ang = angleDeg * Math.PI / 180, ca = Math.Cos(ang), sa = Math.Sin(ang);
            double cp = Math.Cos(Pitch), sp = Math.Sin(Pitch);
            // Zoom so the whole scene (snow base to star tip) fills the window with a small margin.
            const double margin = 0.03;
            double focal = Math.Min(w * (1 - 2 * margin) / (Extent[1] - Extent[0]), h * (1 - 2 * margin) / (Extent[3] - Extent[2]));
            double cx = w / 2.0 - focal * (Extent[0] + Extent[1]) / 2;
            double cy = h / 2.0 + focal * (Extent[2] + Extent[3]) / 2;

            double lastDepth = 0;
            Func<Vec, SKPoint> project = v =>
            {
                Vec d = v - Eye;
                double y = d.Y * cp - d.Z * sp, z = d.Y * sp + d.Z * cp;
                double depth = -z;
                lastDepth = depth;
                return new SKPoint((float)(cx + focal * d.X / depth), (float)(cy - focal * y / depth));
            };

            items.Clear();
            var faceList = Realistic ? realFaces : lowFaces;
            var spriteList = Realistic ? realSprites : lowSprites;

            if (Realistic) AddTufts(ca, sa, cp, sp, focal, cx, cy);

            foreach (var f in faceList)
            {
                Vec a = f.A.RotY(ca, sa), b = f.B.RotY(ca, sa), c = f.C.RotY(ca, sa), n = f.N.RotY(ca, sa);
                Vec centroid = (a + b + c) * (1.0 / 3);
                Vec toEye = (Eye - centroid).Norm();
                if (Vec.Dot(n, toEye) <= 0) continue; // back face

                double kd = Math.Max(0, Vec.Dot(n, KeyDir * -1)), fd = Math.Max(0, Vec.Dot(n, FillDir * -1));
                double spec = 0;
                if (f.Spec > 0)
                {
                    Vec half = ((KeyDir * -1) + toEye).Norm();
                    spec = Math.Pow(Math.Max(0, Vec.Dot(n, half)), 24) * f.Spec;
                }
                double r = f.R * (Ambient[0] + kd * KeyCol[0] + fd * FillCol[0]) + spec + f.ER;
                double gg = f.G * (Ambient[1] + kd * KeyCol[1] + fd * FillCol[1]) + spec + f.EG;
                double bb = f.B_ * (Ambient[2] + kd * KeyCol[2] + fd * FillCol[2]) + spec + f.EB;

                var it = new Item { Face = f, Col = new SKColor(Clamp255(r), Clamp255(gg), Clamp255(bb)) };
                it.P0 = project(a); double d0 = lastDepth;
                it.P1 = project(b); double d1 = lastDepth;
                it.P2 = project(c); double d2 = lastDepth;
                it.Depth = (d0 + d1 + d2) / 3;
                items.Add(it);
            }

            foreach (var s in spriteList)
            {
                Vec p = s.P.RotY(ca, sa);
                var it = new Item { Sprite = s };
                it.P0 = project(p);
                double depth = lastDepth;
                it.Radius = (float)(focal * s.Radius / depth);
                // sprites sit slightly proud of the surface they hang on
                it.Depth = depth - (s.Kind == SpriteKind.StarGlow ? -0.2 : Realistic ? s.Radius * 1.5 + 0.06 : s.Radius * 1.5);
                items.Add(it);
            }

            items.Sort((x, y) => y.Depth.CompareTo(x.Depth));

            foreach (var it in items)
            {
                if (it.Img != null)
                    g.DrawImage(it.Img, (int)(it.P0.X - it.Img.Width / 2), (int)(it.P0.Y - it.Img.Height / 2));
                else if (it.Face != null)
                {
                    triPath.Rewind();
                    triPath.MoveTo(it.P0); triPath.LineTo(it.P1); triPath.LineTo(it.P2); triPath.Close();
                    facePaint.Color = it.Col;
                    g.DrawPath(triPath, facePaint);
                }
                else DrawSprite(g, it, time);
            }

            if (snow) DrawSnow(g, w, h, time);
        }

        SKColor LightColor(Sprite s, double time)
        {
            switch (LightMode)
            {
                case 1: return Hsv(time * 0.12 + s.P.Y * 0.16 + s.Phase * 0.02, 0.85); // rainbow wave rising up the tree
                case 2: return new SKColor(255, 205, 125);
                case 3: return new SKColor(235, 242, 255);
                default: return s.Color;
            }
        }

        void DrawSprite(SKCanvas g, Item it, double time)
        {
            var s = it.Sprite;
            float r = Math.Max(it.Radius, 1.0f);
            float x = it.P0.X, y = it.P0.Y;
            switch (s.Kind)
            {
                case SpriteKind.Ornament:
                {
                    using (var shader = SKShader.CreateRadialGradient(new SKPoint(x - r * 0.35f, y - r * 0.4f), r * 1.55f,
                        new[] { Mix(s.Color, SKColors.White, 0.45), s.Color, Mix(s.Color, SKColors.Black, 0.5) }, new[] { 0f, 0.45f, 1f }, SKShaderTileMode.Clamp))
                    {
                        fill.Shader = shader;
                        g.DrawCircle(x, y, r, fill);
                        fill.Shader = null;
                    }
                    fill.Color = new SKColor(255, 255, 255, 200);
                    g.DrawCircle(x - r * 0.45f, y - r * 0.45f, r * 0.28f, fill);
                    if (s.Cap && r > 2.5f)
                    {
                        // little metal cap and hook
                        fill.Color = new SKColor(200, 170, 90);
                        g.DrawRect(x - r * 0.28f, y - r * 1.12f, r * 0.56f, r * 0.26f, fill);
                        line.Color = new SKColor(210, 200, 170, 160);
                        g.DrawLine(x, y - r * 1.12f, x, y - r * 1.5f, line);
                    }
                    break;
                }
                case SpriteKind.Bulb:
                {
                    SKColor lc = LightColor(s, time);
                    double b;
                    if (LightEffect == 2)        // twinkle
                    {
                        b = 0.5 + 0.5 * Math.Sin(time * s.Speed + s.Phase);
                        b = b * b * 0.75 + 0.25;
                    }
                    else if (LightEffect == 1)   // gentle glow: slow, soft, never dark
                        b = 0.8 + 0.2 * Math.Sin(time * (0.5 + s.Speed * 0.08) + s.Phase);
                    else b = 1.0;                // steady
                    float hr = r * 3.4f;
                    using (var shader = SKShader.CreateRadialGradient(new SKPoint(x, y), hr,
                        new[] { lc.WithAlpha((byte)(200 * b)), lc.WithAlpha(0) }, null, SKShaderTileMode.Clamp))
                    {
                        fill.Shader = shader;
                        g.DrawCircle(x, y, hr, fill);
                        fill.Shader = null;
                    }
                    fill.Color = Mix(new SKColor(40, 30, 30), Mix(lc, SKColors.White, 0.35), b);
                    g.DrawCircle(x, y, r, fill);
                    break;
                }
                case SpriteKind.StarGlow:
                {
                    double b = LightEffect == 0 ? 0.9 : 0.75 + 0.25 * Math.Sin(time * s.Speed);
                    using (var shader = SKShader.CreateRadialGradient(new SKPoint(x, y), r,
                        new[] { s.Color.WithAlpha((byte)(120 * b)), s.Color.WithAlpha(0) }, null, SKShaderTileMode.Clamp))
                    {
                        fill.Shader = shader;
                        g.DrawCircle(x, y, r, fill);
                        fill.Shader = null;
                    }
                    break;
                }
            }
        }

        void DrawSnow(SKCanvas g, int w, int h, double time)
        {
            foreach (var f in flakes)
            {
                double y = (f.Y + time * f.Speed) % 1.0;
                double x = f.X + Math.Sin(time * 0.8 + f.Phase) * 0.02;
                // fade in at the top and out at the bottom so the snow has no hard edges
                double fade = Math.Min(1, Math.Min(y / 0.12, (1 - y) / 0.12));
                float size = (float)(f.Size * w / 260.0);
                fill.Color = new SKColor(255, 255, 255, (byte)(220 * fade));
                g.DrawCircle((float)(x * w), (float)(y * h), size / 2, fill);
            }
        }

        static SKColor Hsv(double h, double sat)
        {
            h = (h % 1 + 1) % 1 * 6;
            int i = (int)h; double f = h - i;
            double p = 1 - sat, q = 1 - sat * f, t = 1 - sat * (1 - f);
            double r, g, b;
            switch (i)
            {
                case 0: r = 1; g = t; b = p; break;
                case 1: r = q; g = 1; b = p; break;
                case 2: r = p; g = 1; b = t; break;
                case 3: r = p; g = q; b = 1; break;
                case 4: r = t; g = p; b = 1; break;
                default: r = 1; g = p; b = q; break;
            }
            return new SKColor((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        static SKColor Mix(SKColor a, SKColor b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return new SKColor(
                (byte)(a.Red + (b.Red - a.Red) * t),
                (byte)(a.Green + (b.Green - a.Green) * t),
                (byte)(a.Blue + (b.Blue - a.Blue) * t));
        }

        public void Dispose()
        {
            ClearTuftCache();
            fill.Dispose(); facePaint.Dispose(); line.Dispose(); triPath.Dispose();
        }
    }
}
