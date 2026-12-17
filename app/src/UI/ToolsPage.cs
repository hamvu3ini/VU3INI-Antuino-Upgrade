using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    /// <summary>Bench measurements between RF OUT and RF IN.</summary>
    public sealed class ToolsPage : Page
    {
        private sealed class Tool
        {
            public string Name, Help; public decimal From, To; public Func<ToolsPage, Sweep, string> Read;
            public override string ToString() { return Name; }
        }

        private static readonly Tool[] Tools =
        {
            new Tool { Name = "Filter", From = 1, To = 30, Help = "1. Join RF OUT and RF IN with a short cable and press Measure the straight link.\n2. Put the filter in between and press Measure with the part.", Read = (p, s) => ReadFilter(s) },
            new Tool { Name = "Cable loss", From = 1.8m, To = 146, Help = "1. Join RF OUT and RF IN with a short cable and press Measure the straight link.\n2. Replace it with the cable you want to test and press Measure with the part.", Read = (p, s) => ReadLoss(s) },
            new Tool { Name = "Cable length or velocity factor", From = 1, To = 100, Help = "1. Join RF OUT and RF IN through a T piece and press Measure the straight link.\n2. Connect the test cable to the T, far end open, and press Measure with the part.\nFill in the length to get the velocity factor. Leave it at 0 to get the length.", Read = (p, s) => p.ReadCable(s) },
            new Tool { Name = "Crystal", From = 9.995m, To = 10.005m, Help = "1. Join RF OUT and RF IN and press Measure the straight link.\n2. Put the crystal in series and press Measure with the part.\nSweep a few kHz around the marked frequency, then narrow it.", Read = (p, s) => ReadCrystal(s) }
        };

        private readonly ComboBox tool = Theme.Choice(230, Tools);
        private readonly Label help = Theme.Label(""), result = Theme.Label("", Theme.Strong, Theme.Navy);
        private readonly NumericUpDown from = Theme.Number(1, 0.02m, 499, 5, 0.1m, 100), to = Theme.Number(30, 0.03m, 499.9m, 5, 0.1m, 100), points = Theme.Number(201, 21, 1001, 0, 50, 70),
            metres = Theme.Number(0, 0, 500, 3, 0.1m, 84), factor = Theme.Number(0.66m, 0.4m, 1, 3, 0.01m, 70);
        private readonly FlowLayoutPanel cableRow;
        private readonly Button straight, part, stopButton;
        private readonly Chart chart = new Chart();
        private CancellationTokenSource stop = new CancellationTokenSource();
        private Sweep reference;

        public ToolsPage(Session session) : base(session, "Tools", "Bench measurements with RF OUT as the source and RF IN as the receiver.")
        {
            straight = Theme.Button("Measure the straight link", async (s, e) => await Guard(() => Run(true)));
            part = Theme.Button("Measure with the part", async (s, e) => await Guard(() => Run(false)), true);
            stopButton = Theme.Button("Stop", (s, e) => stop.Cancel());
            cableRow = Theme.Row(Theme.Label("Cable length m (0 = find it)"), metres, Theme.Label("Velocity factor"), factor);
            tool.SelectedIndexChanged += (s, e) => Pick();
            Theme.Stack(Body, Theme.Row(Theme.Label("Tool"), tool, Theme.Label("From MHz"), from, Theme.Label("to"), to, Theme.Label("Points"), points), help, cableRow, Theme.Row(straight, part, stopButton), result, chart);
            Pick();
        }

        private void Pick()
        {
            var t = (Tool)tool.SelectedItem;
            help.Text = t.Help;
            from.Value = t.From;
            to.Value = t.To;
            cableRow.Visible = tool.SelectedIndex == 2;
            reference = null;
            result.Text = "";
            chart.Show(new Sweep[0]);
            BusyChanged();
        }

        public override void Hidden() { stop.Cancel(); }

        protected override void BusyChanged()
        {
            straight.Enabled = tool.Enabled = !Busy;
            part.Enabled = !Busy && reference != null;
            stopButton.Enabled = Busy;
        }

        private async Task Run(bool isReference)
        {
            if (to.Value <= from.Value) throw new InvalidOperationException("The end frequency must be above the start.");
            await Connect();
            stop = new CancellationTokenSource();
            int n = (int)points.Value;
            uint step = (uint)Math.Max(1, Math.Round((double)(to.Value - from.Value) * 1e6 / (n - 1)));
            Sweep s = await Session.Link.SweepAsync(MeasureMode.Network, (uint)(from.Value * 1000000m), step, n, new Progress<int>(k => { if (Busy) Say("Measuring " + k + " of " + n); }), stop.Token);
            Say("");
            if (isReference)
            {
                reference = s;
                chart.Show(new[] { s });
                result.Text = s.Values[n / 2] < -40 ? "That link looks broken. Check the cable between RF OUT and RF IN." : "Straight link stored. Now put the part in.";
                return;
            }
            Sweep net = s.Minus(reference);
            chart.Show(new[] { net });
            result.Text = ((Tool)tool.SelectedItem).Read(this, net);
        }

        private static string ReadFilter(Sweep s)
        {
            Dip d = Rf.Around(s, Max(s) - 3.0103);
            string lo = double.IsNaN(d.LowMHz) ? "below the sweep" : d.LowMHz.ToString("0.000") + " MHz", hi = double.IsNaN(d.HighMHz) ? "above the sweep" : d.HighMHz.ToString("0.000") + " MHz";
            return "Loss at the best point " + (-d.BestValue).ToString("0.0") + " dB at " + d.CentreMHz.ToString("0.000") + " MHz.   -3 dB points: " + lo + " and " + hi;
        }

        private static double Max(Sweep s) { double m = double.MinValue; foreach (double v in s.Values) m = Math.Max(m, v); return m; }

        private static string ReadLoss(Sweep s)
        {
            string text = "Cable loss:";
            foreach (double mhz in new[] { 3.6, 7.1, 14.2, 28.5, 52, 145 })
            {
                int i = (int)Math.Round((mhz * 1e6 - s.FirstHz) / s.StepHz);
                if (i >= 0 && i < s.Count) text += "   " + mhz + " MHz " + Math.Max(0, -s.Values[i]).ToString("0.0") + " dB";
            }
            return text;
        }

        private string ReadCable(Sweep s)
        {
            double dip = Rf.FirstDipMHz(s);
            if (double.IsNaN(dip)) return "No clear dip found. Widen the range, a longer cable dips at a lower frequency.";
            string at = "First dip at " + dip.ToString("0.000") + " MHz.   ";
            return metres.Value > 0 ? at + "Velocity factor " + Rf.VelocityFactor(dip, (double)metres.Value).ToString("0.000") : at + "Length " + Rf.QuarterWaveMetres(dip, (double)factor.Value).ToString("0.00") + " m at velocity factor " + factor.Value;
        }

        private static string ReadCrystal(Sweep s)
        {
            CrystalResult c = Rf.Crystal(s);
            if (c == null) return "The peak runs off the sweep. Centre it and try again.";
            return "Series resonance " + c.SeriesMHz.ToString("0.000000") + " MHz   Rm " + c.ResistanceOhm.ToString("0") + " ohm   Lm " + c.MotionalMh.ToString("0.0") + " mH   Cm " + c.MotionalFf.ToString("0.0") + " fF   Q " + (double.IsNaN(c.Q) ? "too high to measure" : c.Q.ToString("N0"));
        }
    }
}
