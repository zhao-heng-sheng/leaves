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

        /// <summary>Returns KindCount premultiplied BGRA buffers for one palette.</summary>
        public static byte[][] Build(int theme)
        {
            if (theme < 0) theme = 0;
            if (theme >= ThemeCount) theme = ThemeCount - 1;
            byte[][] result = new byte[KindCount][];
            for (int kind = 0; kind < KindCount; kind++)
            {
                result[kind] = Render(kind, theme);
            }
            return result;
        }

        private static byte[] Render(int kind, int theme)
        {
            int[] palette = Themes[theme];
            int light = palette[kind % palette.Length];
            int dark = palette[(kind + 2) % palette.Length];
            Color cLight = FromRgb(light);
            Color cDark = FromRgb(dark);
            Color vein = Darken(cDark, 0.62f);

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
                            Lighten(cLight, 1.12f), cDark))
                        {
                            g.FillPath(fill, body);
                        }

                        DrawVeins(g, kind, bounds, vein);

                        using (Pen rim = new Pen(Color.FromArgb(90, Lighten(cLight, 1.35f)), Math.Max(1f, Size * 0.012f)))
                        {
                            g.DrawPath(rim, body);
                        }

                        // A soft sheen on the upper third: leaves are waxy, not matte.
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
                    }
                }
                return ToPremultiplied(bmp);
            }
        }

        // ------------------------------------------------------------------
        // Species outlines
        // ------------------------------------------------------------------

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
                    for (int i = 0; i < 70; i++)
                    {
                        int kind = rng.Next(KindCount);
                        float size = 6f + (float)rng.NextDouble() * 8f;
                        float ang = (float)(rng.NextDouble() * 360.0);
                        float x = (float)(rng.NextDouble() * width);
                        float y = height * 0.12f + (float)(rng.NextDouble() * height * 0.86f);
                        float s = size / Size;
                        using (GraphicsPath path = BuildBody(kind))
                        using (Matrix m = new Matrix())
                        {
                            m.Translate(-Size * 0.5f, -Size * 0.5f);
                            m.Scale(s * 2f, s * 2f, MatrixOrder.Append);
                            m.Rotate(ang, MatrixOrder.Append);
                            m.Translate(x, y, MatrixOrder.Append);
                            path.Transform(m);
                            Color c = (i % 11 == 0) ? Darken(FromRgb(pal[3]), 0.72f) : FromRgb(pal[rng.Next(pal.Length)]);
                            using (SolidBrush br = new SolidBrush(Color.FromArgb(238, c.R, c.G, c.B)))
                            {
                                g.FillPath(br, path);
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
