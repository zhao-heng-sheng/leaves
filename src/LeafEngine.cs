using System;

namespace LeafEffect
{
    /// <summary>
    /// The falling-leaf simulation: a fixed pool of leaves, a gusting wind field, a settling
    /// drift that piles up along the bottom of the screen, and cursor air that shoves leaves
    /// aside and scatters the drift.
    /// </summary>
    public sealed class LeafEngine
    {
        public const double PileStep = 8.0;
        public const int MaxLeaves = 3200;

        public struct Leaf
        {
            public double X;
            public double Y;
            public double VX;
            public double VY;
            public double Size;
            public double Rot;
            public double Spin;
            public double Flip;
            public double FlipV;
            public double Phase;
            public double Depth;
            public double Alpha;
            public int Kind;
            public bool Active;
            public bool Settling;
            public double Settle;
        }

        public LeafSettings Settings;
        public double Width;
        public double Height;
        public double Time;
        public Leaf[] Leaves;
        public int LeafCount;

        public double[] PileH;
        public double[] PileV;
        public int PileCount;
        public double PileLine;
        public double PileTarget;

        public double WindNow;
        public double GustNow;
        public double MouseX;
        public double MouseY;
        public int Theme;

        private readonly Rng rng;
        private int cursor;
        private double gustTarget;
        private double gustClock;
        private double spawnDebt;
        private double mousePrevX;
        private double mousePrevY;
        private bool mouseReady;

        public LeafEngine(double width, double height, LeafSettings settings, int seed)
        {
            Width = width;
            Height = height;
            Settings = settings.Clone();
            Theme = Settings.Theme;
            rng = new Rng(seed);
            Leaves = new Leaf[MaxLeaves];
            PileCount = (int)Math.Ceiling(Width / PileStep) + 1;
            PileH = new double[PileCount];
            PileV = new double[PileCount];
            PileTarget = Settings.PileDepth(Height);
            PileLine = Height - PileTarget;
            gustTarget = 0.35;

            Rebuild();
            for (int i = 0; i < LeafCount; i++)
            {
                Leaf l = Leaves[i];
                l.Y = rng.Range(-1.0, 1.0) * Height;
                l.Settling = false;
                l.Alpha = 1.0;
                Leaves[i] = l;
            }
        }

        public double WaterLine
        {
            get { return PileLine; }
        }

        public void ApplySettings(LeafSettings settings)
        {
            bool themeChanged = settings.Theme != Theme;
            Settings = settings.Clone();
            Theme = Settings.Theme;
            PileTarget = Settings.PileDepth(Height);
            PileLine = Height - PileTarget;
            Rebuild();
            if (themeChanged)
            {
                for (int i = 0; i < LeafCount; i++)
                {
                    Leaf l = Leaves[i];
                    l.Kind = rng.RangeI(0, LeafTextures.SpriteCount);
                    Leaves[i] = l;
                }
            }
        }

        private void Rebuild()
        {
            double area = Width * Height / 1000000.0;
            int target = (int)Math.Round(Settings.Density * area);
            if (target < 90) target = 90;
            if (target > MaxLeaves) target = MaxLeaves;
            if (LeafCount == target) return;

            if (target > LeafCount)
            {
                for (int i = LeafCount; i < target; i++)
                {
                    Leaf l = new Leaf();
                    ResetLeaf(ref l, true);
                    Leaves[i] = l;
                }
            }
            LeafCount = target;
        }

        private double PickDepth()
        {
            double r = rng.NextDouble();
            if (r < 0.5) return rng.Range(0.15, 0.42);
            if (r < 0.84) return rng.Range(0.42, 0.72);
            return rng.Range(0.72, 1.0);
        }

        private void ResetLeaf(ref Leaf l, bool anywhere)
        {
            l.Depth = PickDepth();
            l.Size = Settings.LeafSize(l.Depth) * rng.Range(0.78, 1.24);
            l.X = rng.Range(-0.12, 1.12) * Width;
            l.Y = anywhere ? rng.Range(-0.1, 1.0) * Height : rng.Range(-0.30, -0.05) * Height;
            l.VX = 0.0;
            l.VY = Settings.FallSpeed(l.Depth) * rng.Range(0.85, 1.2);
            l.Rot = rng.Range(0.0, Math.PI * 2.0);
            l.Spin = Settings.SpinSpeed(l.Depth) * rng.Range(0.6, 1.5) * (rng.Chance(0.5) ? 1.0 : -1.0);
            l.Flip = rng.Range(0.0, Math.PI * 2.0);
            l.FlipV = rng.Range(0.4, 1.6) * (rng.Chance(0.5) ? 1.0 : -1.0);
            l.Phase = rng.Range(0.0, Math.PI * 2.0);
            l.Kind = rng.RangeI(0, LeafTextures.SpriteCount);
            l.Alpha = 1.0;
            l.Active = true;
            l.Settling = false;
            l.Settle = 0.0;
        }

        public void OnMouse(double x, double y)
        {
            MouseX = x;
            MouseY = y;
            if (!mouseReady)
            {
                mousePrevX = x;
                mousePrevY = y;
                mouseReady = true;
            }
        }

        public void Update()
        {
            Update(1.0 / 60.0);
        }

        public void Update(double dt)
        {
            if (dt <= 0) return;
            if (dt > 0.1) dt = 0.1;
            Time += dt;

            // Wind: a steady component plus a slow gust envelope that occasionally spikes.
            double gustiness = Settings.Gust / 100.0;
            gustClock -= dt;
            if (gustClock <= 0)
            {
                gustClock = rng.Range(1.4, 4.2);
                gustTarget = rng.Chance(0.28) ? rng.Range(0.75, 1.0) : rng.Range(0.10, 0.55);
            }
            GustNow += (gustTarget - GustNow) * Math.Min(1.0, dt * 1.6);
            double windBase = (Settings.Wind / 100.0);
            WindNow = windBase * (0.55 + 0.85 * GustNow * gustiness) + 0.10 * Math.Sin(Time * 0.37);

            double mouseDx = MouseX - mousePrevX;
            double mouseDy = MouseY - mousePrevY;
            mousePrevX = MouseX;
            mousePrevY = MouseY;
            double mouseSpeed = Math.Sqrt(mouseDx * mouseDx + mouseDy * mouseDy);

            int pileUpdates = 0;
            for (int i = 0; i < LeafCount; i++)
            {
                Leaf l = Leaves[i];
                if (!l.Active) continue;

                double depth = l.Depth;
                double fall = Settings.FallSpeed(depth) * (1.0 + 0.28 * Math.Sin(Time * 1.9 + l.Phase));
                double sway = Settings.SwaySpeed(depth) * Math.Sin(Time * 1.15 + l.Phase * 1.7);
                double wind = Settings.WindSpeed(depth) + WindNow * 110.0 * depth;

                if (l.Settling)
                {
                    l.Settle += dt;
                    l.Alpha = 1.0 - Fx.Clamp((l.Settle - 0.25) / 0.55, 0.0, 1.0);
                    l.Y += fall * 0.35 * dt;
                    l.Rot += l.Spin * 0.35 * dt;
                    if (l.Settle > 1.0)
                    {
                        ResetLeaf(ref l, false);
                        Leaves[i] = l;
                    }
                    else
                    {
                        Leaves[i] = l;
                    }
                    continue;
                }

                l.VX *= 0.985;
                l.X += (wind + sway) * dt + l.VX * dt;
                l.Y += fall * dt;
                l.Rot += l.Spin * dt;
                l.Flip += l.FlipV * dt;

                if (Settings.React && mouseSpeed > 1.5)
                {
                    double dx = l.X - MouseX;
                    double dy = l.Y - MouseY;
                    double dist2 = dx * dx + dy * dy;
                    double radius = 110.0 + l.Size * 3.0;
                    if (dist2 < radius * radius)
                    {
                        double dist = Math.Sqrt(dist2) + 0.001;
                        double push = (1.0 - dist / radius) * Math.Min(900.0, mouseSpeed * 26.0);
                        l.VX += dx / dist * push;
                        l.Y += dy / dist * push * 0.35 * dt;
                        l.Spin += (rng.Chance(0.5) ? 1.0 : -1.0) * push * 0.006;
                    }
                }

                int pidx = PileIndex(l.X);
                double ground = PileLine - PileH[pidx] + 2.0;
                if (l.Y >= ground)
                {
                    // Land in the drift: flatten the leaf into the pile and slowly fade out.
                    if (Settings.Pile > 0)
                    {
                        double mass = l.Size * l.Size * 0.00055;
                        if (pileUpdates < 220)
                        {
                            RaisePile(pidx, mass);
                            pileUpdates++;
                        }
                        l.Settling = true;
                        l.Settle = 0.0;
                        l.Y = ground;
                        l.VY = 0.0;
                        l.VX *= 0.2;
                        l.Spin *= 0.25;
                    }
                    else
                    {
                        ResetLeaf(ref l, false);
                    }
                    Leaves[i] = l;
                    continue;
                }

                if (l.X < -Width * 0.25 || l.X > Width * 1.25 || l.Y > Height + 40.0)
                {
                    ResetLeaf(ref l, false);
                }
                Leaves[i] = l;
            }

            // Cursor sweeping across the drift kicks leaves up and digs a shallow trench.
            if (Settings.React && mouseSpeed > 0.6 && PileTarget > 4.0)
            {
                int lo = PileIndex(MouseX - 70.0);
                int hi = PileIndex(MouseX + 70.0);
                double dig = Math.Min(1.6, mouseSpeed * 0.05);
                for (int i = lo; i <= hi; i++)
                {
                    if (i < 0 || i >= PileCount) continue;
                    PileH[i] = Math.Max(0.0, PileH[i] - dig);
                }
                if (rng.Chance(Math.Min(0.55, mouseSpeed * 0.012)))
                {
                    KickLeaf(MouseX + rng.Range(-40.0, 40.0), PileLine - rng.Range(0.0, PileTarget * 0.5));
                }
            }

            UpdatePile(dt);
        }

        private int PileIndex(double x)
        {
            int idx = (int)(x / PileStep);
            if (idx < 0) idx = 0;
            if (idx >= PileCount) idx = PileCount - 1;
            return idx;
        }

        private void RaisePile(int idx, double mass)
        {
            double cap = PileTarget * 0.85;
            double add = Math.Min(mass, 0.9);
            PileH[idx] = Math.Min(cap, PileH[idx] + add);
            if (idx > 0) PileH[idx - 1] = Math.Min(cap, PileH[idx - 1] + add * 0.55);
            if (idx + 1 < PileCount) PileH[idx + 1] = Math.Min(cap, PileH[idx + 1] + add * 0.55);
        }

        private void KickLeaf(double x, double y)
        {
            for (int attempt = 0; attempt < LeafCount; attempt++)
            {
                int idx = cursor;
                cursor = (cursor + 1) % LeafCount;
                Leaf l = Leaves[idx];
                if (!l.Active || !l.Settling) continue;
                l.Settling = false;
                l.Settle = 0.0;
                l.Alpha = 1.0;
                l.X = x;
                l.Y = y;
                l.VX = rng.Range(-260.0, 260.0);
                l.VY = -rng.Range(60.0, 260.0);
                l.Spin = rng.Range(-6.0, 6.0);
                Leaves[idx] = l;
                return;
            }
        }

        private void UpdatePile(double dt)
        {
            if (PileCount < 3) return;
            double relax = Math.Min(0.35, dt * 6.0);
            double drain = Math.Min(1.0, dt * 0.30);
            for (int i = 0; i < PileCount; i++)
            {
                double left = PileH[i > 0 ? i - 1 : i];
                double right = PileH[i + 1 < PileCount ? i + 1 : i];
                double avg = (left + right) * 0.5;
                PileV[i] += (avg - PileH[i]) * relax;
                PileV[i] *= 0.90;
                PileH[i] += PileV[i];
                PileH[i] *= (1.0 - 0.004 * drain);
                // Ceiling drifts column to column so a full drift keeps soft dunes
                // instead of a dead-flat plateau.
                double ceiling = PileTarget * (0.72 + 0.13 * Math.Sin(i * 0.37 + 1.1) + 0.08 * Math.Sin(i * 0.13 + 3.3));
                if (PileH[i] > ceiling) PileH[i] = ceiling;
                if (PileH[i] < 0.0) PileH[i] = 0.0;
            }
            PileH[0] *= 0.94;
            PileH[PileCount - 1] *= 0.94;
        }

        public double PileSurfaceAt(double x)
        {
            int idx = PileIndex(x);
            double h0 = PileH[idx];
            double h1 = idx + 1 < PileCount ? PileH[idx + 1] : h0;
            double t = (x / PileStep) - idx;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            double h = h0 + (h1 - h0) * t;
            return PileLine - h;
        }

        public int CountActive()
        {
            int n = 0;
            for (int i = 0; i < LeafCount; i++) if (Leaves[i].Active) n++;
            return n;
        }

        public int CountSettling()
        {
            int n = 0;
            for (int i = 0; i < LeafCount; i++) if (Leaves[i].Active && Leaves[i].Settling) n++;
            return n;
        }

        public double PilePeak()
        {
            double peak = 0.0;
            for (int i = 0; i < PileCount; i++) if (PileH[i] > peak) peak = PileH[i];
            return peak;
        }
    }
}
