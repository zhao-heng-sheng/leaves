using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LeafEffect
{
    /// <summary>
    /// Rasterises the leaf sprites once at start-up. Six species times five seasonal palettes,
    /// each drawn with a gradient body, a midrib, side veins and a rim light, so the falling
    /// leaves read as leaves at any size instead of coloured blobs.
    /// </summary>
    internal static class LeafTextures
    {
        public const int Size = 128;
        public const int KindCount = 6;
        public const int ThemeCount = 5;
        public const int VariantsPerKind = 10;

        public static int SpriteCount { get { return KindCount * VariantsPerKind; } }
        public const int Maple = 0;
        public const int Ginkgo = 1;
        public const int Plane = 2;
        public const int Willow = 3;
        public const int Oak = 4;
        public const int Heart = 5;

        private static readonly string[] ThemeNames = new string[]
        {
            "秋日暖橙", "初夏新绿", "枯褐干叶", "霜白银灰", "黄昏绛紫"
        };

        private static readonly int[][] Themes = new int[][]
        {
            // 0 autumn
            new int[] { 0xC1502E, 0xE0803A, 0xE9B84A, 0xA8362A, 0xD96A34 },
            // 1 green
            new int[] { 0x4E7A32, 0x6E9B3A, 0x9CBF4E, 0x3D6B2A, 0x86A83C },
            // 2 dry
            new int[] { 0x7A5433, 0x946B3D, 0x5E4327, 0xA37B4E, 0x6B4A2C },
            // 3 frost
            new int[] { 0x8FA3A8, 0xB9C6C4, 0x6E8188, 0xA8B8B4, 0x7C9195 },
            // 4 dusk
            new int[] { 0x6E2A44, 0x8E3A57, 0x4A1B2E, 0xA04767, 0x7A3350 }
        };

        public static string ThemeName(int theme)
        {
            if (theme < 0 || theme >= ThemeNames.Length) return ThemeNames[0];
            return ThemeNames[theme];
        }

        /// <summary>Returns SpriteCount premultiplied BGRA buffers for one palette.</summary>
        public static byte[][] Build(int theme)
        {
            if (theme < 0) theme = 0;
            if (theme >= ThemeCount) theme = ThemeCount - 1;
            byte[][] result = new byte[SpriteCount][];
            for (int sprite = 0; sprite < SpriteCount; sprite++)
            {
                result[sprite] = Render(sprite, theme);
            }
            return result;
        }

        private static byte[] Render(int sprite, int theme)
        {
            int kind = sprite % KindCount;
            int variant = sprite / KindCount;
            Random rng = new Random(0x9E37 + theme * 7919 + sprite * 104729);

            Color cLight;
            Color cDark;
            Color patch;
            VariantColors(theme, kind, variant, rng, out cLight, out cDark, out patch);
            Color vein = Darken(cDark, 0.58f);

            using (Bitmap bmp = new Bitmap(Size, Size, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);

                    GraphicsPath body = BuildBody(kind);
                    if (body == null)
                    {
                        return new byte[Size * Size * 4];
                    }

                    using (body)
                    {
                        RectangleF bounds = body.GetBounds();
                        using (LinearGradientBrush fill = new LinearGradientBrush(
                            new PointF(bounds.Left, bounds.Top), new PointF(bounds.Right, bounds.Bottom),
                            Lighten(cLight, 1.10f), cDark))
                        {
                            g.FillPath(fill, body);
                        }

                        // Everything below is clipped to the leaf silhouette so colour
                        // break-up never leaks outside the outline.
                        g.SetClip(body, CombineMode.Replace);

                        // Large uneven colour patches: half-turned leaves are two-tone
                        // (green core, yellow edge) and sunburnt ones show orange blotches.
                        int patchCount = 2 + rng.Next(3);
                        for (int i = 0; i < patchCount; i++)
                        {
                            float pw = bounds.Width * (0.22f + (float)rng.NextDouble() * 0.34f);
                            float ph = bounds.Height * (0.20f + (float)rng.NextDouble() * 0.30f);
                            float px = bounds.Left + (float)rng.NextDouble() * (bounds.Width - pw * 0.6f) - pw * 0.2f;
                            float py = bounds.Top + (float)rng.NextDouble() * (bounds.Height - ph * 0.6f) - ph * 0.2f;
                            int pa = variant == 9 ? 24 : 34 + rng.Next(46);
                            using (GraphicsPath pp = new GraphicsPath())
                            using (SolidBrush pb = new SolidBrush(Color.FromArgb(pa, patch)))
                            {
                                pp.AddEllipse(px, py, pw, ph);
                                g.FillPath(pb, pp);
                            }
                        }

                        // Rust spots / mould freckles on the older leaves.
                        if (variant >= 4 || rng.NextDouble() < 0.30)
                        {
                            int spots = 3 + rng.Next(7);
                            for (int i = 0; i < spots; i++)
                            {
                                float sr = Size * (0.007f + (float)rng.NextDouble() * 0.020f);
                                float sx = bounds.Left + (float)rng.NextDouble() * bounds.Width;
                                float sy = bounds.Top + (float)rng.NextDouble() * bounds.Height;
                                int sa = 36 + rng.Next(74);
                                using (SolidBrush sb = new SolidBrush(Color.FromArgb(sa, 96, 58, 26)))
                                {
                                    g.FillEllipse(sb, sx - sr, sy - sr, sr * 2f, sr * 2f);
                                }
                            }
                        }

                        // A crease or two where the blade has started to fold.
                        if (variant == 4 || variant == 6 || variant == 8)
                        {
                            using (Pen crease = new Pen(Color.FromArgb(44 + rng.Next(34), Darken(cDark, 0.48f)), Math.Max(1f, Size * 0.007f)))
                            {
                                float x1 = bounds.Left + bounds.Width * (0.18f + (float)rng.NextDouble() * 0.34f);
                                float y1 = bounds.Top + bounds.Height * 0.08f;
                                float x2 = bounds.Left + bounds.Width * (0.46f + (float)rng.NextDouble() * 0.34f);
                                float y2 = bounds.Bottom - bounds.Height * (0.08f + (float)rng.NextDouble() * 0.26f);
                                g.DrawLine(crease, x1, y1, x2, y2);
                            }
                        }

                        DrawVeins(g, kind, bounds, vein);

                        using (GraphicsPath sheen = new GraphicsPath())
                        {
                            RectangleF sb = new RectangleF(
                                bounds.Left + bounds.Width * 0.18f,
                                bounds.Top + bounds.Height * 0.10f,
                                bounds.Width * 0.46f,
                                bounds.Height * 0.26f);
                            sheen.AddEllipse(sb);
                            using (SolidBrush gloss = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                            {
                                g.FillPath(gloss, sheen);
                            }
                        }

                        // Scorched rim on the dry/curled states.
                        if (variant == 5 || variant == 6 || variant == 7 || variant == 8)
                        {
                            using (Pen rim = new Pen(Color.FromArgb(96 + rng.Next(56), Darken(cDark, 0.42f)), Math.Max(1.2f, Size * 0.020f)))
                            {
                                g.DrawPath(rim, body);
                            }
                        }

                        g.ResetClip();

                        // Insect holes: punch transparency straight through the sprite.
                        if (variant != 9 && rng.NextDouble() < 0.62)
                        {
                            PointF[] pts = body.PathPoints;
                            if (pts != null && pts.Length > 0)
                            {
                                g.CompositingMode = CompositingMode.SourceCopy;
                                int holes = 1 + rng.Next(2);
                                for (int i = 0; i < holes; i++)
                                {
                                    PointF c = pts[rng.Next(pts.Length)];
                                    float hr = Size * (0.020f + (float)rng.NextDouble() * 0.030f);
                                    using (SolidBrush clear = new SolidBrush(Color.Transparent))
                                    {
                                        g.FillEllipse(clear, c.X - hr, c.Y - hr, hr * 2f, hr * 2f);
                                    }
                                }
                                g.CompositingMode = CompositingMode.SourceOver;
                            }
                        }
                    }
                }
                return ToPremultiplied(bmp);
            }
        }

        private static GraphicsPath BuildBody(int kind)
        {
            float cx = Size * 0.5f;
            float cy = Size * 0.46f;
            float r = Size * 0.40f;
            switch (kind)
            {
                case Maple:
                    return Star(cx, cy, r * 1.02f, 5, 1.0f, 0.64f, -90f, 1.02f, 0.34f);
                case Plane:
                    return Star(cx, cy + r * 0.06f, r * 1.04f, 3, 1.0f, 0.52f, -90f, 0.84f, 0.38f);
                case Oak:
                    return Star(cx, cy + r * 0.04f, r * 0.94f, 7, 0.82f, 0.68f, -90f, 1.0f, 0.52f);
                case Ginkgo:
                    return GinkgoShape(cx, cy, r);
                case Willow:
                    return WillowShape(cx, cy, r);
                case Heart:
                    return HeartShape(cx, cy, r);
            }
            return Star(cx, cy, r, 5, 1.0f, 0.64f, -90f, 1.02f, 0.34f);
        }

        private static PointF Polar(float cx, float cy, float angleDeg, float radius, float squashX)
        {
            double a = angleDeg * Math.PI / 180.0;
            return new PointF(cx + (float)(Math.Cos(a) * radius * squashX), cy + (float)(Math.Sin(a) * radius));
        }

        /// <summary>Lobed leaf: `tips` points alternating with valleys, smoothed with a light curve.</summary>
        private static GraphicsPath Star(float cx, float cy, float r, int tips, float tipScale, float valleyScale,
                                         float startAngle, float squashX, float tension)
        {
            List<PointF> pts = new List<PointF>();
            float step = 360f / tips;
            for (int i = 0; i < tips; i++)
            {
                float a0 = startAngle + i * step;
                float a1 = a0 + step * 0.5f;
                pts.Add(Polar(cx, cy, a0, r * tipScale, squashX));
                pts.Add(Polar(cx, cy, a1, r * valleyScale, squashX));
            }
            pts.Add(pts[0]);
            GraphicsPath path = new GraphicsPath();
            path.AddCurve(pts.ToArray(), 0, pts.Count - 1, tension);
            path.CloseFigure();

            // Stem: a short stub below the blade keeps the silhouette readable.
            GraphicsPath stem = new GraphicsPath();
            stem.AddLine(cx, cy + r * valleyScale * 0.9f, cx + r * 0.03f, cy + r * 1.28f);
            path.AddPath(stem, false);
            stem.Dispose();
            return path;
        }

        private static GraphicsPath GinkgoShape(float cx, float cy, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float fanCy = cy + r * 0.62f;
            float rad = r * 1.42f;
            path.AddArc(fanCy - rad, fanCy - rad, rad * 2f, rad * 2f, 206f, 128f);
            path.AddLine(fanCy - r * 0.02f, fanCy, fanCy + r * 0.03f, fanCy + r * 0.68f);
            path.CloseFigure();

            // The notch: a second, unfilled wedge carved by drawing it as a separate contour.
            GraphicsPath notch = new GraphicsPath();
            notch.AddLine(cx - r * 0.10f, cy - r * 0.30f, cx, cy + r * 0.16f);
            notch.AddLine(cx, cy + r * 0.16f, cx + r * 0.10f, cy - r * 0.30f);
            notch.CloseFigure();
            path.FillMode = FillMode.Winding;
            path.AddPath(notch, false);
            notch.Dispose();
            return path;
        }

        private static GraphicsPath WillowShape(float cx, float cy, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float top = cy - r * 1.05f;
            float bottom = cy + r * 1.12f;
            float w = r * 0.30f;
            path.AddBezier(cx, top, cx + w * 1.5f, cy - r * 0.45f, cx + w * 1.15f, cy + r * 0.55f, cx, bottom);
            path.AddBezier(cx, bottom, cx - w * 1.15f, cy + r * 0.55f, cx - w * 1.5f, cy - r * 0.45f, cx, top);
            path.CloseFigure();
            return path;
        }

        private static GraphicsPath HeartShape(float cx, float cy, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float top = cy - r * 0.92f;
            float bottom = cy + r * 1.02f;
            path.AddBezier(cx, bottom, cx - r * 0.24f, cy + r * 0.42f, cx - r * 1.10f, cy - r * 0.10f, cx - r * 0.52f, top);
            path.AddBezier(cx - r * 0.52f, top, cx - r * 0.16f, cy - r * 1.18f, cx, cy - r * 0.62f, cx, cy - r * 0.52f);
            path.AddBezier(cx, cy - r * 0.52f, cx, cy - r * 1.18f, cx + r * 0.16f, top, cx + r * 0.52f, top);
            path.AddBezier(cx + r * 0.52f, top, cx + r * 1.10f, cy - r * 0.10f, cx + r * 0.24f, cy + r * 0.42f, cx, bottom);
            path.CloseFigure();
            return path;
        }

        // ------------------------------------------------------------------
        // Detail
        // ------------------------------------------------------------------

        private static void DrawVeins(Graphics g, int kind, RectangleF bounds, Color vein)
        {
            float thickness = Math.Max(1f, Size * 0.009f);
            using (Pen mid = new Pen(Color.FromArgb(150, vein), thickness))
            using (Pen side = new Pen(Color.FromArgb(110, vein), Math.Max(0.8f, Size * 0.006f)))
            {
                mid.StartCap = LineCap.Round;
                mid.EndCap = LineCap.Round;
                float cx = bounds.Left + bounds.Width * 0.5f;

                if (kind == Ginkgo)
                {
                    g.DrawLine(mid, cx, bounds.Top + bounds.Height * 0.72f, cx, bounds.Top + bounds.Height * 0.20f);
                    for (int i = -2; i <= 2; i++)
                    {
                        float tx = cx + i * bounds.Width * 0.19f;
                        g.DrawLine(side, cx, bounds.Top + bounds.Height * 0.5f, tx, bounds.Top + bounds.Height * 0.16f);
                    }
                    return;
                }

                if (kind == Willow)
                {
                    g.DrawLine(mid, cx, bounds.Top + bounds.Height * 0.06f, cx, bounds.Bottom - bounds.Height * 0.06f);
                    for (int i = 0; i < 6; i++)
                    {
                        float y = bounds.Top + bounds.Height * (0.20f + i * 0.12f);
                        g.DrawLine(side, cx, y, cx + bounds.Width * 0.24f, y + bounds.Height * 0.05f);
                        g.DrawLine(side, cx, y, cx - bounds.Width * 0.24f, y + bounds.Height * 0.05f);
                    }
                    return;
                }

                g.DrawLine(mid, cx, bounds.Top + bounds.Height * 0.10f, cx, bounds.Bottom - bounds.Height * 0.02f);
                int spokes = kind == Maple ? 5 : 4;
                for (int s = 0; s < spokes; s++)
                {
                    float startY = bounds.Top + bounds.Height * (0.24f + s * 0.14f);
                    float spread = bounds.Width * (0.30f - s * 0.03f);
                    g.DrawLine(side, cx, startY, cx + spread, startY - bounds.Height * 0.14f);
                    g.DrawLine(side, cx, startY, cx - spread, startY - bounds.Height * 0.14f);
                }
            }
        }

        // ------------------------------------------------------------------
        // Colour helpers
        // ------------------------------------------------------------------

        public static Color ThemeColor(int theme, int index)
        {
            if (theme < 0 || theme >= ThemeCount) theme = 0;
            int[] palette = Themes[theme];
            int i = ((index % palette.Length) + palette.Length) % palette.Length;
            return FromRgb(palette[i]);
        }

        private static Color FromRgb(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }

        private static Color Lighten(Color c, float factor)
        {
            return Color.FromArgb(c.A,
                (int)Math.Min(255, c.R * factor),
                (int)Math.Min(255, c.G * factor),
                (int)Math.Min(255, c.B * factor));
        }

        private static Color Darken(Color c, float factor)
        {
            return Color.FromArgb(c.A, (int)(c.R * factor), (int)(c.G * factor), (int)(c.B * factor));
        }

        /// <summary>
        /// A strip of loose leaves for the drift surface. Drawn once per season and blitted as a
        /// single sprite, which keeps the pile detailed without hundreds of per-leaf draw calls:
        /// the leaves are tiny there and the veins only add noise at that scale.
        /// </summary>
        public static byte[] PileDeco(int theme, int width, int height)
        {
            try
            {
                if (theme < 0 || theme >= ThemeCount) theme = 0;
                using (Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    Random rng = new Random(0x5EAF + theme * 131);
                    int[] pal = Themes[theme];
                    for (int i = 0; i < 26; i++)
                    {
                        int kind = rng.Next(KindCount);
                        float size = 6f + (float)rng.NextDouble() * 8f;
                        float ang = (float)(rng.NextDouble() * 360.0);
                        float x = (float)(rng.NextDouble() * width);
                        float y = height * (0.30f + (float)rng.NextDouble() * 0.68f);
                        float s = size / Size;
                        using (GraphicsPath path = BuildBody(kind))
                        using (Matrix m = new Matrix())
                        {
                            m.Translate(-Size * 0.5f, -Size * 0.5f);
                            m.Scale(s * 2f, s * 2f, MatrixOrder.Append);
                            m.Rotate(ang, MatrixOrder.Append);
                            m.Translate(x, y, MatrixOrder.Append);
                            path.Transform(m);
                            int variant = rng.Next(VariantsPerKind);
                            Color light;
                            Color dark;
                            Color blotch;
                            VariantColors(theme, kind, variant, rng, out light, out dark, out blotch);
                            Color c = rng.Next(5) == 0 ? dark : light;
                            using (SolidBrush br = new SolidBrush(Color.FromArgb(186, c.R, c.G, c.B)))
                            {
                                g.FillPath(br, path);
                            }
                            if (rng.NextDouble() < 0.22)
                            {
                                float br2 = size * 0.26f;
                                using (SolidBrush sb = new SolidBrush(Color.FromArgb(64, 88, 54, 26)))
                                {
                                    g.FillEllipse(sb, x - br2, y - br2, br2 * 2f, br2 * 2f);
                                }
                            }
                        }
                    }
                    return ToPremultiplied(bmp);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
        private static void VariantColors(int theme, int kind, int variant, Random rng,
            out Color light, out Color dark, out Color patch)
        {
            int[] palette = Themes[theme];
            Color a = FromRgb(palette[kind % palette.Length]);
            Color b = FromRgb(palette[(kind + 2) % palette.Length]);

            float hue = 0f;
            float sat = 1f;
            float val = 1f;
            switch (variant)
            {
                case 0: hue = -14f; sat = 0.80f; val = 1.03f; break;   // not fully turned: green core
                case 1: hue = 0f; sat = 1.00f; val = 1.06f; break;     // golden
                case 2: hue = 10f; sat = 1.06f; val = 1.00f; break;    // amber
                case 3: hue = 20f; sat = 1.10f; val = 0.95f; break;    // maple orange-red
                case 4: hue = -6f; sat = 0.82f; val = 0.72f; break;    // faded
                case 5: hue = 5f; sat = 0.58f; val = 0.80f; break;     // mottled brown
                case 6: hue = 28f; sat = 1.10f; val = 0.84f; break;    // deep red-brown
                case 7: hue = -20f; sat = 1.12f; val = 0.92f; break;   // shaded green
                case 8: hue = 15f; sat = 0.88f; val = 0.62f; break;    // scorched, dark
                default: hue = -30f; sat = 0.40f; val = 1.18f; break;  // frosted, pale
            }

            float jh = (float)(rng.NextDouble() * 8.0 - 4.0);
            float js = 0.94f + (float)rng.NextDouble() * 0.12f;
            float jv = 0.94f + (float)rng.NextDouble() * 0.12f;

            Color baseCol = ShiftHsv(a, hue + jh, sat * js, val * jv);
            light = Lighten(baseCol, 1.08f);
            dark = ShiftHsv(b, hue + jh + 6f, sat * js * 0.95f, val * jv * 0.80f);
            patch = ShiftHsv(a, hue + jh + 42f, 0.32f + (float)rng.NextDouble() * 0.30f, 0.52f + (float)rng.NextDouble() * 0.22f);
        }

        private static Color ShiftHsv(Color c, float hueDeg, float satMul, float valMul)
        {
            float h;
            float s;
            float v;
            ColorToHsv(c, out h, out s, out v);
            h = (h + hueDeg + 360f) % 360f;
            s = Math.Max(0f, Math.Min(1f, s * satMul));
            v = Math.Max(0f, Math.Min(1f, v * valMul));
            return HsvToColor(h, s, v);
        }

        private static void ColorToHsv(Color c, out float h, out float s, out float v)
        {
            float r = c.R / 255f;
            float g = c.G / 255f;
            float b = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            float d = max - min;
            h = 0f;
            if (d > 0.00001f)
            {
                if (max == r) h = 60f * (((g - b) / d) % 6f);
                else if (max == g) h = 60f * (((b - r) / d) + 2f);
                else h = 60f * (((r - g) / d) + 4f);
            }
            if (h < 0f) h += 360f;
            s = max <= 0f ? 0f : d / max;
            v = max;
        }

        private static Color HsvToColor(float h, float s, float v)
        {
            float c = v * s;
            float x = c * (1f - Math.Abs(((h / 60f) % 2f) - 1f));
            float m = v - c;
            float r = 0f;
            float g = 0f;
            float b = 0f;
            if (h < 60f) { r = c; g = x; }
            else if (h < 120f) { r = x; g = c; }
            else if (h < 180f) { g = c; b = x; }
            else if (h < 240f) { g = x; b = c; }
            else if (h < 300f) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb(
                (int)Math.Round((r + m) * 255f),
                (int)Math.Round((g + m) * 255f),
                (int)Math.Round((b + m) * 255f));
        }

        private static byte[] ToPremultiplied(Bitmap bmp)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            byte[] raw = new byte[w * h * 4];
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + y * data.Stride), raw, y * w * 4, w * 4);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            for (int i = 0; i < raw.Length; i += 4)
            {
                int a = raw[i + 3];
                if (a == 255) continue;
                raw[i] = (byte)(raw[i] * a / 255);
                raw[i + 1] = (byte)(raw[i + 1] * a / 255);
                raw[i + 2] = (byte)(raw[i + 2] * a / 255);
            }
            return raw;
        }
    }
}
