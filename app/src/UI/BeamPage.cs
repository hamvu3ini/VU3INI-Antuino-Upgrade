using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    /// <summary>Records signal level against heading and draws the beam's pattern.</summary>
    public sealed class BeamPage : Page
    {
        private const int Samples = 5;
        private readonly NumericUpDown mhz = Theme.Number(14.2m, 0.02m, 499.9m, 4, 0.01m, 100), heading = Theme.Number(0, 0, 359, 0, 10, 64), step = Theme.Number(15, 1, 90, 0, 5, 56);
        private readonly List<BeamPoint> points = new List<BeamPoint>();
        private readonly PolarChart chart = new PolarChart();
        private readonly Label result = Theme.Label("", Theme.Strong, Theme.Navy);
        private readonly Button record;

        public BeamPage(Session session) : base(session, "Beam pattern", "Plot your Yagi or Hexbeam with the Antuino as a field strength meter.")
        {
            record = Theme.Button("Record this heading", async (s, e) => await Guard(Record), true);
            Label help = Theme.Label("1. Put a short whip on RF IN and place the Antuino several wavelengths away from the beam.\n2. Transmit a steady carrier on a clear frequency at low power, as your licence allows.\n3. Turn the beam to the heading shown, press Record, and repeat all the way round. Keep power and frequency the same.\nNever connect a transmitter to RF IN. It would destroy the Antuino.");
            Theme.Stack(Body, help, Theme.Row(Theme.Label("Frequency MHz"), mhz, Theme.Label("Heading"), heading, Theme.Label("Step"), step, record, Theme.Button("Undo last", (s, e) => Undo()), Theme.Button("Clear", (s, e) => { points.Clear(); Redraw(); }), Theme.Button("Save CSV", (s, e) => Save())), result, chart);
        }

        protected override void BusyChanged() { record.Enabled = !Busy; }

        private async Task Record()
        {
            await Connect();
            await Session.Link.SetModeAsync(MeasureMode.Power);
            await Session.Link.SetFrequencyAsync((uint)(mhz.Value * 1000000m));
            double sum = 0;
            for (int i = 0; i < Samples; i++) sum += (await Session.Link.ReadAsync(CancellationToken.None)).Value;
            double h = (double)heading.Value;
            points.RemoveAll(p => p.Heading == h);
            points.Add(new BeamPoint { Heading = h, Dbm = sum / Samples });
            heading.Value = (heading.Value + step.Value) % 360;
            Redraw();
            Say(h + " degrees: " + (sum / Samples).ToString("0.0") + " dBm" + (sum / Samples < -80 ? ". That is close to the noise, move nearer or use more power." : ""));
        }

        private void Undo() { if (points.Count > 0) { heading.Value = (decimal)points[points.Count - 1].Heading; points.RemoveAt(points.Count - 1); Redraw(); } }

        private void Redraw()
        {
            chart.Show(points);
            BeamResult r = Beam.Analyse(points);
            result.Text = r == null ? "" : "Peak " + r.PeakDbm.ToString("0.0") + " dBm at " + r.PeakHeading + " degrees" + (double.IsNaN(r.FrontToBack) ? "" : "   Front to back " + r.FrontToBack.ToString("0.0") + " dB") + (double.IsNaN(r.Width) ? "" : "   Beam width " + r.Width.ToString("0") + " degrees");
        }

        private void Save()
        {
            if (points.Count == 0) { Say("Nothing recorded yet.", true); return; }
            Directory.CreateDirectory(AppInfo.MeasureFolder);
            using (var d = new SaveFileDialog { Filter = "CSV file|*.csv", InitialDirectory = AppInfo.MeasureFolder, FileName = "Beam " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllLines(d.FileName, new[] { "heading_degrees,level_dbm" }.Concat(points.OrderBy(p => p.Heading).Select(p => string.Format(CultureInfo.InvariantCulture, "{0},{1:0.00}", p.Heading, p.Dbm))));
                    Say("Saved.");
                }
                catch (IOException e) { Say(e.Message, true); }
                catch (UnauthorizedAccessException e) { Say(e.Message, true); }
            }
        }
    }
}
