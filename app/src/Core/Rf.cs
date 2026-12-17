using System;
using System.Collections.Generic;
using System.Linq;

namespace Vu3ini.Antuino.Core
{
    public sealed class Band
    {
        public string Name; public double LowMHz, HighMHz, CentreMHz, SpanMHz;
        /// <summary>Same order and centres as the firmware's band buttons.</summary>
        public static readonly Band[] All =
        {
            New("160m", 1.8, 2.0, 1.9, .5), New("80m", 3.5, 3.9, 3.7, .5), New("60m", 5.35, 5.37, 5.36, .1), New("40m", 7, 7.3, 7.15, .5),
            New("30m", 10.1, 10.15, 10.125, .1), New("20m", 14, 14.35, 14.175, .5), New("17m", 18.068, 18.168, 18.118, .5),
            New("15m", 21, 21.45, 21.225, .5), New("12m", 24.89, 24.99, 24.94, .1), New("10m", 28, 29.7, 28.85, 5),
            New("6m", 50, 54, 52, 5), New("2m", 144, 148, 146, 5), New("70cm", 430, 440, 435, 10)
        };
        private static Band New(string n, double lo, double hi, double c, double s) { return new Band { Name = n, LowMHz = lo, HighMHz = hi, CentreMHz = c, SpanMHz = s }; }
    }

    /// <summary>Loss of a coax cable: a times root f plus b times f, in dB per 100 m with f in MHz.</summary>
    public sealed class Coax
    {
        public string Name; public double A, B;
        public double Loss(double mhz, double metres) { return (A * Math.Sqrt(mhz) + B * mhz) * metres / 100; }
        public override string ToString() { return Name; }
        /// <summary>Typical catalogue figures. Old or wet cable is worse, so measuring it is better.</summary>
        public static readonly Coax[] All =
        {
            new Coax { Name = "RG-58 (typical)", A = 1.381, B = 0.0226 }, new Coax { Name = "RG-8X (typical)", A = 0.971, B = 0.0210 },
            new Coax { Name = "RG-213 (typical)", A = 0.515, B = 0.0174 }, new Coax { Name = "LMR-240 (typical)", A = 0.794, B = 0.0011 },
            new Coax { Name = "LMR-400 (typical)", A = 0.401, B = 0.00085 }
        };
    }

    public sealed class Dip { public double CentreMHz, BestValue, LowMHz = double.NaN, HighMHz = double.NaN; public double WidthKHz { get { return (HighMHz - LowMHz) * 1000; } } }

    public sealed class CrystalResult { public double SeriesMHz, WidthHz, Q, ResistanceOhm, MotionalMh, MotionalFf; }

    /// <summary>The sums behind the Measure, Tools and Beam pages.</summary>
    public static class Rf
    {
        public const double LightSpeed = 299.792458;   // metres times MHz
        public const double MaxSwr = 99.9;

        public static double SwrFromLoss(double lossDb)
        {
            double g = Math.Pow(10, -Math.Max(0, lossDb) / 20);
            return g > 0.98 ? MaxSwr : (1 + g) / (1 - g);
        }

        public static double LossFromSwr(double swr) { return swr <= 1 ? 100 : 20 * Math.Log10((swr + 1) / (swr - 1)); }

        /// <summary>Return loss at the antenna end. The signal passes the cable twice.</summary>
        public static double AtAntenna(double lossDb, double cableDb) { return Math.Max(0, lossDb - 2 * cableDb); }

        private static double Cross(Sweep s, int a, int b, double level)
        {
            double va = s.Values[a], vb = s.Values[b], t = Math.Abs(vb - va) < 1e-9 ? 0 : (level - va) / (vb - va);
            return s.MHz(a) + t * (s.MHz(b) - s.MHz(a));
        }

        /// <summary>The peak of a sweep and where it falls below a level on each side. NaN when it runs off the sweep.</summary>
        public static Dip Around(Sweep s, double level)
        {
            int best = Array.IndexOf(s.Values, s.Values.Max());
            var d = new Dip { CentreMHz = s.MHz(best), BestValue = s.Values[best] };
            if (d.BestValue < level) return d;
            for (int i = best; i > 0; i--) if (s.Values[i - 1] < level) { d.LowMHz = Cross(s, i - 1, i, level); break; }
            for (int i = best; i < s.Count - 1; i++) if (s.Values[i + 1] < level) { d.HighMHz = Cross(s, i, i + 1, level); break; }
            return d;
        }

        /// <summary>Resonance and the 2:1 SWR bandwidth from a return loss sweep.</summary>
        public static Dip Resonance(Sweep s, double swrLimit = 2) { return Around(s, LossFromSwr(swrLimit)); }

        /// <summary>First dip of an open cable hung across the RF OUT to RF IN link.</summary>
        public static double FirstDipMHz(Sweep s)
        {
            double top = s.Values.Max();
            for (int i = 1; i < s.Count - 1; i++)
            {
                int from = Math.Max(0, i - s.Count / 50 - 1), to = Math.Min(s.Count - 1, i + s.Count / 50 + 1);
                if (s.Values[i] < top - 10 && Enumerable.Range(from, to - from + 1).All(k => s.Values[k] >= s.Values[i])) return s.MHz(i);
            }
            return double.NaN;
        }

        public static double QuarterWaveMetres(double mhz, double velocityFactor) { return velocityFactor * LightSpeed / (4 * mhz); }
        public static double VelocityFactor(double mhz, double metres) { return metres * 4 * mhz / LightSpeed; }

        /// <summary>Crystal figures from a pass sweep in which 0 dB means a straight link, with 50 ohm on each side.</summary>
        public static CrystalResult Crystal(Sweep s)
        {
            Dip d = Around(s, s.Values.Max() - 3.0103);
            if (double.IsNaN(d.LowMHz) || double.IsNaN(d.HighMHz)) return null;
            double rm = 100 * (Math.Pow(10, -Math.Min(0, d.BestValue) / 20) - 1);
            double bw = d.WidthKHz * 1000, f0 = d.CentreMHz * 1e6;
            if (bw <= 0) return null;
            double lm = (rm + 100) / (2 * Math.PI * bw);
            return new CrystalResult
            {
                SeriesMHz = d.CentreMHz, WidthHz = bw, ResistanceOhm = rm, MotionalMh = lm * 1e3,
                MotionalFf = 1e15 / (Math.Pow(2 * Math.PI * f0, 2) * lm), Q = rm > 0.5 ? 2 * Math.PI * f0 * lm / rm : double.NaN
            };
        }
    }

    public sealed class BeamPoint { public double Heading, Dbm; }

    public sealed class BeamResult { public double PeakHeading, PeakDbm, FrontToBack = double.NaN, Width = double.NaN; }

    public static class Beam
    {
        private const double BackTolerance = 15;

        private static double Level(List<BeamPoint> sorted, double heading)
        {
            heading = (heading % 360 + 360) % 360;
            BeamPoint before = sorted.LastOrDefault(p => p.Heading <= heading), after = sorted.FirstOrDefault(p => p.Heading >= heading);
            double h1 = before == null ? sorted.Last().Heading - 360 : before.Heading, h2 = after == null ? sorted[0].Heading + 360 : after.Heading;
            double v1 = (before ?? sorted.Last()).Dbm, v2 = (after ?? sorted[0]).Dbm;
            return h2 - h1 < 1e-9 ? v1 : v1 + (v2 - v1) * (heading - h1) / (h2 - h1);
        }

        public static BeamResult Analyse(IEnumerable<BeamPoint> points)
        {
            List<BeamPoint> s = points.OrderBy(p => p.Heading).ToList();
            if (s.Count == 0) return null;
            BeamPoint peak = s.OrderByDescending(p => p.Dbm).First();
            var r = new BeamResult { PeakHeading = peak.Heading, PeakDbm = peak.Dbm };
            double back = (peak.Heading + 180) % 360;
            if (s.Any(p => Distance(p.Heading, back) <= BackTolerance)) r.FrontToBack = peak.Dbm - Level(s, back);
            if (s.Count >= 8)
            {
                double right = Edge(s, peak, 1), left = Edge(s, peak, -1);
                if (!double.IsNaN(left + right)) r.Width = left + right;
            }
            return r;
        }

        private static double Distance(double a, double b) { double d = Math.Abs(a - b) % 360; return Math.Min(d, 360 - d); }

        private static double Edge(List<BeamPoint> s, BeamPoint peak, int side)
        {
            for (double a = 0; a <= 180; a += 0.5) if (Level(s, peak.Heading + side * a) <= peak.Dbm - 3) return a;
            return double.NaN;
        }
    }
}
