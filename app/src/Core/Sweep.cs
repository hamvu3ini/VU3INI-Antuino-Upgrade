using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Vu3ini.Antuino.Core
{
    /// <summary>One sweep: return loss in dB for SWR, dBm (or dB after a reference) otherwise.</summary>
    public sealed class Sweep
    {
        private const string Header = "frequency_hz,value_db,swr";
        private const int MaxPoints = 20000;

        public string Name = "";
        public MeasureMode Mode { get; private set; }
        public double FirstHz { get; private set; }
        public double StepHz { get; private set; }
        public double[] Values { get; private set; }
        public int Count { get { return Values.Length; } }

        public Sweep(MeasureMode mode, double firstHz, double stepHz, double[] values)
        {
            Mode = mode; FirstHz = firstHz; StepHz = stepHz; Values = values;
        }

        public double MHz(int i) { return (FirstHz + StepHz * i) / 1e6; }

        private Sweep With(Func<int, double> value) { return new Sweep(Mode, FirstHz, StepHz, Enumerable.Range(0, Count).Select(value).ToArray()) { Name = Name }; }

        public Sweep Minus(Sweep reference)
        {
            if (!SameRange(reference)) throw new InvalidOperationException("The reference has a different range. Measure it again.");
            return With(i => Values[i] - reference.Values[i]);
        }

        public bool SameRange(Sweep o) { return o != null && o.Mode == Mode && o.Count == Count && o.FirstHz == FirstHz && o.StepHz == StepHz; }

        public Sweep WithoutCable(Coax coax, double metres) { return With(i => Rf.AtAntenna(Values[i], coax.Loss(MHz(i), metres))); }

        public void SaveCsv(string path)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            var lines = new List<string> { "# VU3INI Antuino Upgrade," + Mode, Header };
            for (int i = 0; i < Count; i++)
                lines.Add(string.Format(c, "{0:0},{1:0.00},{2}", FirstHz + StepHz * i, Values[i], Mode == MeasureMode.Swr ? Rf.SwrFromLoss(Values[i]).ToString("0.00", c) : ""));
            File.WriteAllLines(path, lines);
        }

        public static Sweep LoadCsv(string path)
        {
            string[] lines = File.ReadLines(path).Take(MaxPoints + 3).ToArray();
            MeasureMode mode;
            if (lines.Length < 4 || lines.Length > MaxPoints + 2 || !lines[0].StartsWith("# VU3INI Antuino Upgrade,", StringComparison.Ordinal)
                || !Enum.TryParse(lines[0].Split(',')[1], out mode) || !Enum.IsDefined(typeof(MeasureMode), mode) || lines[1] != Header)
                throw new InvalidDataException("This is not a sweep saved by this program.");
            var hz = new List<double>(); var v = new List<double>();
            foreach (string line in lines.Skip(2))
            {
                string[] f = line.Split(',');
                double a = 0, b = 0;
                if (f.Length != 3 || !Parse(f[0], out a) || !Parse(f[1], out b) || a <= 0 || a > 1e9) throw new InvalidDataException("The sweep file is damaged.");
                hz.Add(a); v.Add(b);
            }
            if (hz[1] <= hz[0]) throw new InvalidDataException("The sweep file is damaged.");
            return new Sweep(mode, hz[0], hz[1] - hz[0], v.ToArray()) { Name = Path.GetFileNameWithoutExtension(path) };
        }

        private static bool Parse(string s, out double d) { return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && !double.IsNaN(d) && !double.IsInfinity(d); }
    }
}
