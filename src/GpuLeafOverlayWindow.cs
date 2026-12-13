using System;
using System.Drawing;
using SharpDX.Mathematics.Interop;
using Color4 = SharpDX.Color4;
using Matrix3x2 = SharpDX.Matrix3x2;
using RectangleF = SharpDX.RectangleF;
using Vector2 = SharpDX.Vector2;
using D2D1 = SharpDX.Direct2D1;
using DXGI = SharpDX.DXGI;
using DComp = SharpDX.DirectComposition;

namespace LeafEffect
{
    /// <summary>
    /// One click-through DirectComposition overlay per monitor. Leaves are drawn from
    /// pre-rasterised sprite atlases (six species per seasonal palette), so the GPU samples
    /// a small bitmap per leaf instead of tessellating a path every frame.
    /// </summary>
    public sealed class GpuLeafOverlayWindow : IOverlay, IDisposable
    {
        private readonly GpuContext gpu;
        private readonly WindowTracker tracker;
        private readonly int seed;

        public LeafSettings Settings;

        public IntPtr Handle { get { return hwnd; } }
        public Rectangle Bounds { get; private set; }
        public double Scale { get; private set; }
        public LeafEngine Engine { get; private set; }

        private IntPtr hwnd;
        private DXGI.SwapChain1 swapChain;
        private D2D1.Bitmap1 target;
        private DComp.Visual visual;
        private DComp.Target compositionTarget;
        private int dipWidth;
        private int dipHeight;
        private bool rending;

        private D2D1.SolidColorBrush pileEdge;
        private D2D1.SolidColorBrush pileShade;
        private D2D1.SolidColorBrush cursorDot;
        private D2D1.SolidColorBrush cursorRing;
        private D2D1.LinearGradientBrush pileFill;
        private D2D1.GradientStopCollection pileStops;

        private D2D1.Bitmap1[] leafBitmaps;
        private D2D1.Bitmap1 pileDeco;
        private int loadedTheme = -1;

        private struct Deco
        {
            public double X;
            public double Offset;
            public double Size;
            public double Rot;
            public double Alpha;
            public int Kind;
        }

        private Deco[] decos;

        private long lastRenderTicks;
        private int frames;
        private double simMs;
        private double maxSimMs;
        private double renderMs;
        private double maxRenderMs;

        public GpuLeafOverlayWindow(GpuContext gpu, WindowTracker tracker, Rectangle physicalBounds,
                                    uint dpi, uint systemDpi, LeafSettings settings, int seed)
        {
            this.gpu = gpu;
            this.tracker = tracker;
            this.seed = seed;
            Settings = settings.Clone();
            Bounds = physicalBounds;
            Scale = dpi > 0 ? dpi / 96.0 : 1.0;
            if (Scale < 1.0) Scale = 1.0;
            dipWidth = Math.Max(1, (int)Math.Round(physicalBounds.Width / Scale));
            dipHeight = Math.Max(1, (int)Math.Round(physicalBounds.Height / Scale));

            CreateSurface();
            CreateBrushes();
            EnsureTextures(Settings.Theme);
            BuildDecos();

            Engine = new LeafEngine(dipWidth, dipHeight, Settings, seed);

            DebugLog.Write("leaf overlay hwnd=" + hwnd + " bounds=" + physicalBounds + " dpi=" + dpi +
                           " dip=" + dipWidth + "x" + dipHeight + " theme=" + Settings.Theme +
                           " leaves=" + Engine.LeafCount + " pileCols=" + Engine.PileCount +
                           " pileTarget=" + Engine.PileTarget.ToString("F1"));
            Render();
        }

        private void CreateSurface()
        {
            int exStyle = Native.WS_EX_NOREDIRECTIONBITMAP | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST |
                          Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            hwnd = Native.CreateWindowEx(exStyle, (IntPtr)OverlayWindowClass.Atom, IntPtr.Zero, Native.WS_POPUP,
                Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height,
                IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                throw new InvalidOperationException("CreateWindowEx failed: " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            }

            swapChain = gpu.CreateSwapChain(dipWidth, dipHeight);
            target = gpu.CreateTargetBitmap(swapChain);
            visual = gpu.CreateVisual();
            visual.Content = swapChain;
            RawMatrix3x2 transform = new RawMatrix3x2((float)Scale, 0, 0, (float)Scale, 0, 0);
            visual.SetTransform(ref transform);
            compositionTarget = gpu.CreateTarget(hwnd);
            compositionTarget.Root = visual;
            gpu.Commit();

            Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
            Native.SetWindowPos(hwnd, new IntPtr(Native.HWND_TOPMOST), 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        private void CreateBrushes()
        {
            D2D1.DeviceContext ctx = gpu.Context;
            pileEdge = new D2D1.SolidColorBrush(ctx, new Color4(0.95f, 0.78f, 0.45f, 1f)) { Opacity = 0.26f };
            pileShade = new D2D1.SolidColorBrush(ctx, new Color4(0.16f, 0.10f, 0.06f, 1f)) { Opacity = 0.22f };
            cursorDot = new D2D1.SolidColorBrush(ctx, new Color4(1f, 0.96f, 0.86f, 1f)) { Opacity = 0.30f };
            cursorRing = new D2D1.SolidColorBrush(ctx, new Color4(1f, 0.96f, 0.86f, 1f)) { Opacity = 0.12f };
        }

        private void EnsureTextures(int theme)
        {
            if (theme == loadedTheme && leafBitmaps != null) return;
            if (leafBitmaps != null)
            {
                for (int i = 0; i < leafBitmaps.Length; i++)
                {
                    if (leafBitmaps[i] != null) leafBitmaps[i].Dispose();
                }
            }
            byte[][] raw = LeafTextures.Build(theme);
            leafBitmaps = new D2D1.Bitmap1[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                leafBitmaps[i] = gpu.CreateSpriteBitmap(raw[i], LeafTextures.Size, LeafTextures.Size);
            }
            loadedTheme = theme;

            // Pile palette follows the season.
            if (pileStops != null) pileStops.Dispose();
            if (pileFill != null) pileFill.Dispose();
            Color top = LeafTextures.ThemeColor(theme, 1);
            Color bottom = LeafTextures.ThemeColor(theme, 0);
            D2D1.GradientStop[] stops = new D2D1.GradientStop[3];
            stops[0].Position = 0f;
            stops[0].Color = new Color4(top.R / 255f, top.G / 255f, top.B / 255f, 0.50f);
            stops[1].Position = 0.45f;
            stops[1].Color = new Color4(bottom.R / 255f, bottom.G / 255f, bottom.B / 255f, 0.55f);
            stops[2].Position = 1f;
            stops[2].Color = new Color4(bottom.R / 255f * 0.50f, bottom.G / 255f * 0.50f, bottom.B / 255f * 0.50f, 0.60f);
            pileStops = new D2D1.GradientStopCollection(gpu.Context, stops, D2D1.Gamma.StandardRgb, D2D1.ExtendMode.Clamp);
            D2D1.LinearGradientBrushProperties props = new D2D1.LinearGradientBrushProperties();
            props.StartPoint = new RawVector2(0f, 0f);
            props.EndPoint = new RawVector2(0f, 1f);
            pileFill = new D2D1.LinearGradientBrush(gpu.Context, props, pileStops);

            if (pileDeco != null) { pileDeco.Dispose(); pileDeco = null; }
            byte[] decoRaw = LeafTextures.PileDeco(theme, 256, 34);
            if (decoRaw != null) pileDeco = gpu.CreateSpriteBitmap(decoRaw, 256, 34);
        }

        private void BuildDecos()
        {
            int columns = Math.Max(2, (int)Math.Ceiling(dipWidth / LeafEngine.PileStep));
            int count = Math.Min(0, columns);
            decos = new Deco[count];
            Rng rng = new Rng(seed * 31 + 7);
            for (int i = 0; i < count; i++)
            {
                Deco d = new Deco();
                d.X = i * (double)dipWidth / count + rng.Range(-3.0, 3.0);
                d.Offset = rng.Range(0.06, 0.95);
                d.Size = rng.Range(6.0, 15.0);
                d.Rot = rng.Range(0.0, Math.PI * 2.0);
                d.Alpha = rng.Range(0.55, 0.95);
                d.Kind = rng.RangeI(0, LeafTextures.SpriteCount);
                decos[i] = d;
            }
        }

        private long lastTick;

        public void Update(double cursorX, double cursorY)
        {
            if (hwnd == IntPtr.Zero || Engine == null) return;

            // Leaf motion is slow enough that a dense scene can render at 30 fps without
            // looking stepped, which halves the per-frame draw count on big monitors.
            long nowTick = System.Diagnostics.Stopwatch.GetTimestamp();
            long interval = (Engine.LeafCount > 300 ? 32L : 16L) * System.Diagnostics.Stopwatch.Frequency / 1000L;
            if (lastTick != 0 && nowTick - lastTick < interval) return;
            double frameDt = lastTick == 0 ? 1.0 / 60.0 : (nowTick - lastTick) / (double)System.Diagnostics.Stopwatch.Frequency;
            lastTick = nowTick;

            double lx = cursorX - Bounds.X;
            double ly = cursorY - Bounds.Y;
            if (lx < -40 || ly < -40 || lx > dipWidth + 40 || ly > dipHeight + 40)
            {
                lx = -1000;
                ly = -1000;
            }
            Engine.OnMouse(lx, ly);

            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Engine.Update(frameDt);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            simMs = (t1 - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (simMs > maxSimMs) maxSimMs = simMs;

            Render();
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            renderMs = (t2 - t1) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (renderMs > maxRenderMs) maxRenderMs = renderMs;

            frames++;
            if ((frames % 120) == 0)
            {
                DebugLog.Write("leaf frames=" + frames +
                               " sim=" + simMs.ToString("F2") + "ms" +
                               " render=" + renderMs.ToString("F2") + "ms" +
                               " maxSim=" + maxSimMs.ToString("F2") +
                               " maxRender=" + maxRenderMs.ToString("F2") +
                               " active=" + Engine.CountActive() +
                               " settling=" + Engine.CountSettling() +
                               " pilePeak=" + Engine.PilePeak().ToString("F1") +
                               " gust=" + Engine.GustNow.ToString("F2"));
                simMs = 0;
                renderMs = 0;
                maxSimMs = 0;
                maxRenderMs = 0;
            }
        }

        public void ApplySettings(LeafSettings settings)
        {
            Settings = settings.Clone();
            EnsureTextures(Settings.Theme);
            if (Engine != null) Engine.ApplySettings(Settings);
        }

        public void Render()
        {
            if (hwnd == IntPtr.Zero || target == null || rending) return;
            rending = true;
            try
            {
                D2D1.DeviceContext ctx = gpu.Context;
                ctx.Target = target;
                ctx.BeginDraw();
                ctx.Clear(null);

                DrawPile(ctx);
                DrawLeaves(ctx);
                if (Settings.React) DrawCursor(ctx);

                ctx.Transform = new RawMatrix3x2(1, 0, 0, 1, 0, 0);
                ctx.EndDraw();
                swapChain.Present(0, DXGI.PresentFlags.None);
            }
            catch (Exception ex)
            {
                DebugLog.WriteAlways("leaf render failed: " + ex.GetType().Name + " " + ex.Message);
            }
            finally
            {
                rending = false;
            }
        }

        private void DrawPile(D2D1.DeviceContext ctx)
        {
            if (Engine.PileTarget < 2.0 || pileFill == null) return;

            using (D2D1.PathGeometry geo = new D2D1.PathGeometry(gpu.D2dFactory))
            {
                D2D1.GeometrySink sink = geo.Open();
                sink.BeginFigure(new RawVector2(0, (float)Engine.PileSurfaceAt(0)), D2D1.FigureBegin.Filled);
                for (double x = LeafEngine.PileStep; x < dipWidth; x += LeafEngine.PileStep)
                {
                    // Three-tap blur: the height field is simulated at 8 DIP resolution and
                    // a raw sample would show as sharp spikes along the drift's crest.
                    double y0 = Engine.PileSurfaceAt(Math.Max(0.0, x - LeafEngine.PileStep));
                    double y1 = Engine.PileSurfaceAt(x);
                    double y2 = Engine.PileSurfaceAt(Math.Min(dipWidth, x + LeafEngine.PileStep));
                    float smooth = (float)((y0 + 2.0 * y1 + y2) * 0.25);
                    float fluff = (float)(Math.Sin(x * 0.41) * 0.55 + Math.Sin(x * 0.13 + 1.7) * 0.85 + Math.Sin(x * 0.87 + 0.4) * 0.30);
                    sink.AddLine(new RawVector2((float)x, smooth + fluff));
                }
                sink.AddLine(new RawVector2(dipWidth, (float)Engine.PileSurfaceAt(dipWidth)));
                sink.AddLine(new RawVector2(dipWidth, dipHeight));
                sink.AddLine(new RawVector2(0, dipHeight));
                sink.EndFigure(D2D1.FigureEnd.Closed);
                sink.Close();
                sink.Dispose();

                float top = (float)(Engine.PileLine - Engine.PileTarget);
                float height = Math.Max(1f, (float)Engine.PileTarget * 2f);
                pileFill.Transform = Matrix3x2.Translation(0f, top);
                pileFill.EndPoint = new RawVector2(0f, height);
                ctx.FillGeometry(geo, pileFill);

                // A shallow dark band along the very bottom grounds the drift.
                ctx.DrawGeometry(geo, pileShade, 0.5f);
                ctx.DrawGeometry(geo, pileEdge, 1.3f);
            }

            if (pileDeco != null)
            {
                // One 256x44 scatter tile per 256 DIP, each following the local crest,
                // so the drift surface is loose leaves rather than one stretched strip.
                int tiles = Math.Max(1, (int)Math.Ceiling(dipWidth / 256.0));
                float tw = (float)(dipWidth / tiles);
                for (int i = 0; i < tiles; i++)
                {
                    float x0 = (float)(i * dipWidth / tiles);
                    double mid = x0 + tw * 0.5;
                    float topY = (float)Engine.PileSurfaceAt(mid) - 3f;
                    float h = Math.Min(34f, (float)Engine.PileTarget * 0.95f + 8f);
                    ctx.DrawBitmap(pileDeco, new RectangleF(x0, topY, tw, h), 0.92f,
                        D2D1.BitmapInterpolationMode.Linear);
                    // A second, fainter layer just below the crest softens the step
                    // between the loose surface leaves and the solid body of the drift.
                    if (Engine.PileTarget > 30.0)
                    {
                        ctx.DrawBitmap(pileDeco, new RectangleF(x0 + 17f, topY + 20f, tw, h), 0.52f,
                            D2D1.BitmapInterpolationMode.Linear);
                    }
                }
            }
            ctx.Transform = new RawMatrix3x2(1, 0, 0, 1, 0, 0);
        }

        private void DrawLeaves(D2D1.DeviceContext ctx)
        {
            if (leafBitmaps == null) return;
            LeafEngine.Leaf[] leaves = Engine.Leaves;
            int count = Engine.LeafCount;
            for (int i = 0; i < count; i++)
            {
                LeafEngine.Leaf l = leaves[i];
                if (!l.Active || l.Alpha <= 0.03) continue;
                D2D1.Bitmap1 bmp = leafBitmaps[l.Kind];
                if (bmp == null) continue;

                float s = (float)l.Size;
                if (s < 1.5f) s = 1.5f;
                float flip = (float)Math.Abs(Math.Cos(l.Flip));
                float sx = s / LeafTextures.Size * (0.38f + 0.62f * flip);
                float sy = s / LeafTextures.Size * (0.86f + 0.14f * flip);
                float op = (float)(l.Alpha * (0.58 + 0.42 * l.Depth));

                Matrix3x2 m = Matrix3x2.Translation(-LeafTextures.Size * 0.5f, -LeafTextures.Size * 0.5f)
                              * Matrix3x2.Scaling(sx, sy)
                              * Matrix3x2.Rotation((float)l.Rot)
                              * Matrix3x2.Translation((float)l.X, (float)l.Y);
                ctx.Transform = new RawMatrix3x2(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);
                ctx.DrawBitmap(bmp, new RectangleF(0, 0, LeafTextures.Size, LeafTextures.Size),
                    op, D2D1.BitmapInterpolationMode.Linear);
            }
            ctx.Transform = new RawMatrix3x2(1, 0, 0, 1, 0, 0);
        }

        private void DrawCursor(D2D1.DeviceContext ctx)
        {
            double mx = Engine.MouseX;
            double my = Engine.MouseY;
            if (mx < 0 || my < 0 || mx > dipWidth || my > dipHeight) return;
            RawVector2 c = new RawVector2((float)mx, (float)my);
            ctx.FillEllipse(new D2D1.Ellipse(c, 3.2f, 3.2f), cursorDot);
            ctx.DrawEllipse(new D2D1.Ellipse(c, 13f, 13f), cursorRing, 1.0f);
        }

        public void Close()
        {
            Dispose();
        }

        public void Dispose()
        {
            if (hwnd != IntPtr.Zero)
            {
                Native.ShowWindow(hwnd, 0);
                Native.DestroyWindow(hwnd);
                hwnd = IntPtr.Zero;
            }
            if (compositionTarget != null)
            {
                try { compositionTarget.Root = null; } catch (Exception) { }
                compositionTarget.Dispose();
                compositionTarget = null;
            }
            if (visual != null) { visual.Dispose(); visual = null; }
            if (target != null) { target.Dispose(); target = null; }
            if (swapChain != null) { swapChain.Dispose(); swapChain = null; }

            if (leafBitmaps != null)
            {
                for (int i = 0; i < leafBitmaps.Length; i++)
                {
                    if (leafBitmaps[i] != null) leafBitmaps[i].Dispose();
                }
                leafBitmaps = null;
            }
            if (pileFill != null) { pileFill.Dispose(); pileFill = null; }
            if (pileStops != null) { pileStops.Dispose(); pileStops = null; }
            if (pileDeco != null) { pileDeco.Dispose(); pileDeco = null; }
            if (pileEdge != null) { pileEdge.Dispose(); pileEdge = null; }
            if (pileShade != null) { pileShade.Dispose(); pileShade = null; }
            if (cursorDot != null) { cursorDot.Dispose(); cursorDot = null; }
            if (cursorRing != null) { cursorRing.Dispose(); cursorRing = null; }
        }
    }
}
