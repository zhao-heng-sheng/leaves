using System;

namespace LeafEffect
{
    /// <summary>
    /// Everything the falling-leaf simulation needs to know about taste. Values are plain
    /// integers so the settings window sliders map one to one, while the derived helpers turn
    /// them into the double precision the simulation wants.
    /// </summary>
    public sealed class LeafSettings
    {
        public int Density = 420;      // leaves per square metre of screen, scaled by area
        public int Speed = 3;          // 1..5 fall speed
        public int Sway = 55;          // 0..100 side to side drift amplitude
        public int Wind = 30;          // 0..100 steady wind
        public int Gust = 45;          // 0..100 gustiness
        public int Size = 3;           // 1..5 leaf scale
        public int Pile = 55;          // 0..100 how deep the leaf drift on the ground grows
        public int Spin = 55;          // 0..100 tumbling speed
        public int Theme = 0;          // 0 autumn, 1 green, 2 dry, 3 frost, 4 dusk
        public bool Tumble = true;     // rotate and flip while falling
        public bool React = true;      // the cursor pushes leaves around

        public LeafSettings Clone()
        {
            LeafSettings copy = new LeafSettings();
            copy.Density = Density;
            copy.Speed = Speed;
            copy.Sway = Sway;
            copy.Wind = Wind;
            copy.Gust = Gust;
            copy.Size = Size;
            copy.Pile = Pile;
            copy.Spin = Spin;
            copy.Theme = Theme;
            copy.Tumble = Tumble;
            copy.React = React;
            return copy;
        }

        public static LeafSettings Default()
        {
            return new LeafSettings();
        }

        /// <summary>Terminal drop speed in DIP per second.</summary>
        public double FallSpeed(double depth)
        {
            double baseSpeed = 55.0 + Speed * 22.0;
            return baseSpeed * (0.55 + 0.9 * depth);
        }

        /// <summary>Leaf half-length in DIP, so near leaves read roughly four times the far ones.</summary>
        public double LeafSize(double depth)
        {
            double baseSize = 9.0 + Size * 5.0;
            return baseSize * (0.55 + 1.15 * depth);
        }

        /// <summary>Lateral sway amplitude in DIP per second.</summary>
        public double SwaySpeed(double depth)
        {
            return (Sway / 100.0) * 120.0 * (0.5 + 0.7 * depth);
        }

        public double WindSpeed(double depth)
        {
            return (Wind / 100.0) * 90.0 * (0.45 + 0.75 * depth);
        }

        public double SpinSpeed(double depth)
        {
            return (Spin / 100.0) * 5.5 * (0.6 + 0.8 * depth);
        }

        /// <summary>Target drift depth at the bottom of the screen, in DIP.</summary>
        public double PileDepth(double screenHeight)
        {
            if (Pile <= 0) return 0.0;
            return screenHeight * 0.16 * (0.15 + 1.05 * (Pile / 100.0));
        }
    }

    /// <summary>Tiny xorshift generator so every overlay is deterministic for a given seed.</summary>
    public sealed class Rng
    {
        private uint x, y, z, w;

        public Rng(int seed)
        {
            uint s = (uint)seed;
            if (s == 0) s = 0x9E3779B9;
            x = s;
            y = s * 1812433253u + 1u;
            z = y * 1812433253u + 1u;
            w = z * 1812433253u + 1u;
        }

        public uint NextUInt()
        {
            uint t = x ^ (x << 11);
            x = y; y = z; z = w;
            w = w ^ (w >> 19) ^ t ^ (t >> 8);
            return w;
        }

        public double NextDouble()
        {
            return (NextUInt() >> 8) * (1.0 / 16777216.0);
        }

        public double Range(double lo, double hi)
        {
            return lo + (hi - lo) * NextDouble();
        }

        public int RangeI(int lo, int hi)
        {
            if (hi <= lo) return lo;
            return lo + (int)(NextUInt() % (uint)(hi - lo));
        }

        public bool Chance(double p)
        {
            return NextDouble() < p;
        }
    }

    internal static class Fx
    {
        public static double Clamp(double v, double lo, double hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        public static float ClampF(float v, float lo, float hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        public static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        public static double SmoothStep(double t)
        {
            t = Clamp(t, 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        public static double EaseOut(double t)
        {
            double u = 1.0 - Clamp(t, 0.0, 1.0);
            return 1.0 - u * u * u;
        }
    }
}
