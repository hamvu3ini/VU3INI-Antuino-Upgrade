using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    /// <summary>Live reading, ham band buttons and sweeps.</summary>
    public sealed class MeasurePage : Page
    {
        private const int LiveMs = 450;
        private const int MaxTraces = 5;

        private readonly Label big = Theme.Label("--", Theme.Huge, Theme.Navy), detail = Theme.Label("Not connected", null, Theme.Dim), result = Theme.Label("", Theme.Strong, Theme.Navy);
        private readonly Button connect, sweepButton, stopButton;
        private readonly ComboBox mode = Theme.Choice(170, "SWR", "Signal level (PWR)", "Network (SNA)"), coax;
        private readonly NumericUpDown centre = Theme.Number(7.15m, 0.02m, 499.9m, 4, 0.01m, 100), span = Theme.Number(0.5m, 0.001m, 130m, 3, 0.1m, 82), points = Theme.Number(101, 21, 1001, 0, 50, 70),
            length = Theme.Number(0, 0, 500, 1, 1, 70);
        private readonly CheckBox beep = new CheckBox { Text = "Beep follows SWR", AutoSize = true, Font = Theme.Normal, Margin = new Padding(0, Theme.Px(7), Theme.Px(10), 0) };
        private readonly CheckedListBox list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Normal, IntegralHeight = false };
        private readonly Chart chart = new Chart();
        private readonly FlowLayoutPanel bands;
        private readonly List<Sweep> sweeps = new List<Sweep>();
        private readonly System.Windows.Forms.Timer live = new System.Windows.Forms.Timer { Interval = LiveMs };
        private readonly Beeper beeper = new Beeper();
        private CancellationTokenSource stop = new CancellationTokenSource();
        private bool reading;

        public MeasurePage(Session session) : base(session, "Measure", "Press a band to jump there, then sweep it. The Antuino's own screen follows.")
        {
            connect = Theme.Button("Connect", async (s, e) => await Guard(ToggleConnection));
            sweepButton = Theme.Button("Sweep", async (s, e) => await Guard(SweepAsync), true);
            stopButton = Theme.Button("Stop", (s, e) => stop.Cancel());
            coax = Theme.Choice(150, new object[] { "No correction" }.Concat(Coax.All).ToArray());
            bands = Theme.Row(Band.All.Select((b, i) => (Control)BandButton(b, i)).ToArray());
            coax.SelectedIndexChanged += (s, e) => Redraw();
            length.ValueChanged += (s, e) => Redraw();
            list.ItemCheck += (s, e) => BeginInvoke((Action)Redraw);
            live.Tick += async (s, e) => await LiveAsync();
            Session.LinkChanged += ShowConnection;

            var side = new Panel { Dock = DockStyle.Right, Width = Theme.Px(215), Padding = new Padding(Theme.Px(10), 0, 0, 0) };
            FlowLayoutPanel files = Theme.Row(Theme.Button("Save CSV", (s, e) => Save()), Theme.Button("Open CSV", (s, e) => OpenFile()), Theme.Button("Remove", (s, e) => RemoveSelected()));
            files.Dock = DockStyle.Bottom;
            side.Controls.Add(list);
            side.Controls.Add(files);
            Label head = Theme.Label("Saved sweeps", Theme.Strong);
            head.Dock = DockStyle.Top;
            side.Controls.Add(head);
            var middle = new Panel();
            chart.Dock = DockStyle.Fill;
            middle.Controls.Add(chart);
            middle.Controls.Add(side);
            Theme.Stack(Body, Theme.Row(connect, big, detail), bands,
                Theme.Row(Theme.Label("Measure"), mode, Theme.Label("Centre MHz"), centre, Theme.Label("Span MHz"), span, Theme.Label("Points"), points, sweepButton, stopButton, beep),
                Theme.Row(Theme.Label("Show SWR at the antenna, cable"), coax, Theme.Label("length m"), length, result), middle);
            ShowConnection();
        }

        private Button BandButton(Band b, int index)
        {
            Button button = Theme.Button(b.Name, async (s, e) => await Guard(() => Jump(b, index)));
            button.Padding = new Padding(Theme.Px(3), Theme.Px(2), Theme.Px(3), Theme.Px(2));
            button.Margin = new Padding(0, Theme.Px(3), Theme.Px(5), Theme.Px(5));
            return button;
        }

        private async Task Jump(Band b, int index)
        {
            centre.Value = (decimal)b.CentreMHz;
            span.Value = (decimal)b.SpanMHz;
            if (Session.Link.IsOpen) await Session.Link.SetBandAsync(index);
        }

        private async Task ToggleConnection()
        {
            if (Session.Link.IsOpen) { await Session.Link.CloseAsync(); Session.RaiseLinkChanged(); }
            else await Connect();
        }

        private void ShowConnection()
        {
            bool open = Session.Link.IsOpen;
            connect.Text = open ? "Disconnect" : "Connect";
            if (!open) { big.Text = "--"; detail.Text = "Not connected"; }
            BusyChanged();
        }

        public override void Shown() { live.Start(); ShowConnection(); }
        public override void Hidden() { live.Stop(); stop.Cancel(); }

        protected override void BusyChanged()
        {
            bool open = Session.Link.IsOpen;
            sweepButton.Enabled = open && !Busy;
            stopButton.Enabled = Busy;
            connect.Enabled = bands.Enabled = mode.Enabled = !Busy;
        }

        private async Task LiveAsync()
        {
            if (reading || Busy || !Session.Link.IsOpen) return;
            reading = true;
            try
            {
                Reading r = await Session.Link.ReadAsync(CancellationToken.None);
                if (Busy) return;
                big.Text = r.Mode == MeasureMode.Swr ? "SWR " + r.Swr.ToString("0.00") : r.Value.ToString("0.0") + " dBm";
                detail.Text = (r.Hz / 1e6).ToString("0.000000") + " MHz" + (r.Mode == MeasureMode.Swr ? "\nReturn loss " + r.Value.ToString("0.0") + " dB" : "\n" + (r.Mode == MeasureMode.Power ? "Signal level" : "Network"))
                    + "\nSupply " + r.SupplyVolts.ToString("0.00") + " V" + (r.Interference ? "   Outside signal, SWR may be wrong" : "");
                detail.ForeColor = r.Interference ? Theme.Bad : Theme.Dim;
                if (beep.Checked && r.Mode == MeasureMode.Swr) beeper.Play(r.Swr);
            }
            catch (DeviceException e) { if (!Session.Link.IsOpen) { Session.RaiseLinkChanged(); } Say(e.Message, true); }
            finally { reading = false; }
        }

        private async Task SweepAsync()
        {
            stop = new CancellationTokenSource();
            int n = (int)points.Value;
            double first = (double)(centre.Value - span.Value / 2) * 1e6, width = (double)span.Value * 1e6;
            if (first < 20000) first = 20000;
            if (first + width > 499999999) throw new InvalidDataException("That sweep runs past 500 MHz.");
            uint step = (uint)Math.Max(1, Math.Round(width / (n - 1)));
            var progress = new Progress<int>(k => { if (Busy) Say("Measuring " + k + " of " + n); });
            Sweep s = await Session.Link.SweepAsync((MeasureMode)mode.SelectedIndex, (uint)first, step, n, progress, stop.Token);
            s.Name = s.MHz(0).ToString("0.0##") + "-" + s.MHz(n - 1).ToString("0.0##") + " " + DateTime.Now.ToString("HH.mm.ss");
            Add(s);
            Say("");
        }

        private void Add(Sweep s)
        {
            if (sweeps.Count == MaxTraces) { sweeps.RemoveAt(MaxTraces - 1); list.Items.RemoveAt(MaxTraces - 1); }
            for (int i = 0; i < list.Items.Count; i++) if (sweeps[i].Mode != s.Mode) list.SetItemChecked(i, false);
            sweeps.Insert(0, s);
            list.Items.Insert(0, s.Name);
            list.SetItemChecked(0, true);
            list.SelectedIndex = 0;
            Redraw();
        }

        private void Redraw()
        {
            var cable = coax.SelectedItem as Coax;
            double metres = (double)length.Value;
            List<Sweep> shown = sweeps.Where((s, i) => i < list.Items.Count && list.GetItemChecked(i))
                .Select(s => cable != null && metres > 0 && s.Mode == MeasureMode.Swr ? s.WithoutCable(cable, metres) : s).ToList();
            chart.Show(shown);
            result.Text = shown.Count == 0 ? "" : Describe(shown[0]);
        }

        private static string Describe(Sweep s)
        {
            if (s.Mode != MeasureMode.Swr) return "Peak " + s.Values.Max().ToString("0.0") + " dBm at " + s.MHz(Array.IndexOf(s.Values, s.Values.Max())).ToString("0.000") + " MHz";
            Dip d = Rf.Resonance(s);
            string text = "Best SWR " + Rf.SwrFromLoss(d.BestValue).ToString("0.00") + " at " + d.CentreMHz.ToString("0.000") + " MHz";
            if (d.BestValue < Rf.LossFromSwr(2)) return text + ", never under 2:1";
            return double.IsNaN(d.WidthKHz) ? text + ", 2:1 range runs off the sweep" : text + ", under 2:1 for " + d.WidthKHz.ToString("N0") + " kHz";
        }

        private void Save()
        {
            int i = list.SelectedIndex;
            if (i < 0) { Say("Choose a sweep in the list first.", true); return; }
            Directory.CreateDirectory(AppInfo.MeasureFolder);
            using (var d = new SaveFileDialog { Filter = "CSV file|*.csv", InitialDirectory = AppInfo.MeasureFolder, FileName = sweeps[i].Name + ".csv" })
                if (d.ShowDialog(this) == DialogResult.OK) FileWork(() => { sweeps[i].SaveCsv(d.FileName); Say("Saved."); });
        }

        private void OpenFile()
        {
            using (var d = new OpenFileDialog { Filter = "CSV file|*.csv", InitialDirectory = Directory.Exists(AppInfo.MeasureFolder) ? AppInfo.MeasureFolder : "" })
                if (d.ShowDialog(this) == DialogResult.OK) FileWork(() => Add(Sweep.LoadCsv(d.FileName)));
        }

        private void FileWork(Action work)
        {
            try { work(); }
            catch (InvalidDataException e) { Say(e.Message, true); }
            catch (IOException e) { Say(e.Message, true); }
            catch (UnauthorizedAccessException e) { Say(e.Message, true); }
        }

        private void RemoveSelected()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            sweeps.RemoveAt(i);
            list.Items.RemoveAt(i);
            Redraw();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { live.Dispose(); beeper.Dispose(); Session.LinkChanged -= ShowConnection; }
            base.Dispose(disposing);
        }
    }

    /// <summary>Short tones that rise as the SWR falls.</summary>
    public sealed class Beeper : IDisposable
    {
        private const int Rate = 22050, Ms = 110, Tones = 12;
        private readonly SoundPlayer[] players = new SoundPlayer[Tones];

        /// <summary>0 for a poor match, the top tone for SWR 1.0.</summary>
        public static int ToneFor(double swr) { return (int)Math.Round((Tones - 1) * Math.Max(0, Math.Min(1, (4 - swr) / 3))); }

        public void Play(double swr)
        {
            int i = ToneFor(swr);
            if (players[i] == null) players[i] = new SoundPlayer(Wave(300 * Math.Pow(2, i / 4.5)));
            players[i].Stream.Position = 0;
            players[i].Play();
        }

        public static MemoryStream Wave(double hz)
        {
            int n = Rate * Ms / 1000;
            var m = new MemoryStream();
            var w = new BinaryWriter(m);
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 2); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(n * 2);
            for (int i = 0; i < n; i++) w.Write((short)(9000 * Math.Sin(Math.PI * i / n) * Math.Sin(2 * Math.PI * hz * i / Rate)));
            w.Flush();
            m.Position = 0;
            return m;
        }

        public void Dispose() { foreach (SoundPlayer p in players) if (p != null) p.Dispose(); }
    }
}
