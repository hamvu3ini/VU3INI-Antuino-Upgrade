using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    /// <summary>The step by step upgrade. Each step has its own checks and opens the next one when they pass.</summary>
    public sealed class UpgradePage : Page
    {
        private sealed class Step
        {
            public string Title, Instructions, Action;
            public Func<Task> Work;
            public bool CanSkip, Done, Skipped;
            public Control Extra;
            public readonly List<KeyValuePair<bool, string>> Checks = new List<KeyValuePair<bool, string>>();
        }

        private readonly List<Step> steps;
        private readonly Label[] stepLabels;
        private readonly Label title = Theme.Label("", Theme.Title, Theme.Navy), instructions = Theme.Label("");
        private readonly FlowLayoutPanel checks = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        private readonly Panel extra = new Panel { Height = Theme.Px(76) };
        private readonly ProgressBar bar = new ProgressBar { Height = Theme.Px(8), Style = ProgressBarStyle.Continuous };
        private readonly Button action, back, next, skip, cancel;
        private readonly ComboBox ports = new ComboBox { Width = Theme.Px(330), Font = Theme.Normal, Margin = new Padding(0, Theme.Px(4), Theme.Px(8), 0) };
        private readonly ComboBox load = Theme.Choice(240, "50 ohm, expect SWR 1.0", "100 ohm, expect SWR 2.0", "150 ohm, expect SWR 3.0", "25 ohm, expect SWR 2.0");
        private Button trim;
        private CancellationTokenSource stop = new CancellationTokenSource();
        private int current;
        private double trimLoss = double.NaN;
        private bool backupAccepted;

        public UpgradePage(Session session) : base(session, "Upgrade your Antuino", "Follow the steps from top to bottom. A step opens when the one before it has passed its checks.")
        {
            action = Theme.Button("", async (s, e) => await RunStep(), true);
            back = Theme.Button("Back", (s, e) => Go(current - 1));
            next = Theme.Button("Next step", (s, e) => Go(current + 1), true);
            skip = Theme.Button("Skip this step", (s, e) => { steps[current].Skipped = true; Go(current + 1); });
            cancel = Theme.Button("Stop", (s, e) => stop.Cancel());
            steps = BuildSteps();
            stepLabels = steps.Select((s, i) => new Label { Text = (i + 1) + "   " + s.Title, AutoSize = false, Height = Theme.Px(40), Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Theme.Px(10), 0, 0, 0), Font = Theme.Normal }).ToArray();
            var list = new Panel { Width = Theme.Px(205), Dock = DockStyle.Left, BackColor = Color.White };
            foreach (Label l in stepLabels.Reverse()) list.Controls.Add(l);
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Px(18), 0, 0, 0) };
            instructions.AutoSize = false;
            right.Resize += (s, e) => FitInstructions();
            Theme.Stack(right, title, instructions, extra, Theme.Row(action, cancel), bar, checks);
            FlowLayoutPanel foot = Theme.Row(back, skip, next);
            foot.Dock = DockStyle.Bottom;
            right.Controls.Add(foot);
            Body.Controls.Add(right);
            Body.Controls.Add(list);
            Go(0);
        }

        private void FitInstructions()
        {
            int width = Math.Max(200, instructions.Parent == null ? 600 : instructions.Parent.ClientSize.Width - Theme.Px(24));
            instructions.Height = TextRenderer.MeasureText(instructions.Text, Theme.Normal, new Size(width, 0), TextFormatFlags.WordBreak).Height + Theme.Px(14);
        }

        private List<Step> BuildSteps()
        {
            trim = Theme.Button("Trim with this 100 ohm resistor", async (s, e) => await Guard(TrimAsync));
            ports.DropDownStyle = ComboBoxStyle.DropDown;
            return new List<Step>
            {
                new Step { Title = "Connect", Action = "Check the Antuino", Work = ConnectStep,
                    Instructions = "1. Close the Arduino IDE and any serial monitor.\n2. Plug the Antuino into this PC with a USB data cable and switch it on.\n3. Choose its port below. The Antuino shows up as USB-SERIAL CH340.\n\nDo not choose a port that belongs to a transceiver. Opening it can key the transmitter.",
                    Extra = Theme.Row(ports, Theme.Button("Find again", (s, e) => FindPorts()), Theme.Button("Install USB driver", (s, e) => InstallDriver())) },
                new Step { Title = "Back up", Action = "Make the backup", Work = BackupStep,
                    Instructions = "This copies the program and the calibration from the Antuino to your Documents folder. Everything is read twice and compared. Nothing is written to the Antuino.\n\nYou can put this backup back at any time from the Backups page." },
                new Step { Title = "Install", Action = "Install the upgrade", Work = InstallStep,
                    Instructions = "This writes the new firmware and checks every byte of it. It takes about 30 seconds.\n\nKeep the USB cable in and leave the Antuino switched on until this step has finished. If it is interrupted, run the step again. Your old calibration stays in its own place and is not touched." },
                new Step { Title = "Calibrate: open", Action = "Measure open", Work = () => CalibrateStep(false), CanSkip = true,
                    Instructions = "1. Remove everything from the RF IN socket, adapters too.\n2. Keep your hand away from the socket.\n3. Press Measure open.\n\nThe Antuino measures 15 frequencies, so every ham band gets its own calibration." },
                new Step { Title = "Calibrate: short", Action = "Measure short", Work = () => CalibrateStep(true), CanSkip = true,
                    Instructions = "1. Put a short on RF IN. A BNC plug with its centre pin joined to its body by the shortest possible wire will do.\n2. Press Measure short.\n\nThis cancels most of the error of the Antuino's own bridge. You can skip it if you have no short, SWR will then be a little less accurate." },
                new Step { Title = "Check", Action = "Measure this resistor", Work = CheckStep, CanSkip = true,
                    Instructions = "Put a known resistor on RF IN with very short leads, choose it below and measure. Use carbon or metal film, not wire-wound. Start with 50 ohm, then 100 ohm.\n\nIf the 100 ohm reading is off by the same amount everywhere, the Trim button corrects it.",
                    Extra = Theme.Row(load, trim) },
                new Step { Title = "Finish", Action = "Save the report", Work = FinishStep,
                    Instructions = "Switch the Antuino off and on once. Check that:\n\n1. The splash screen says VU3INI Antuino Upgrade for one and a half seconds.\n2. The home screen shows v3.0 and a BAND button.\n3. Turning the knob to BAND and pressing it opens the ham band buttons. Turn to a band, press, and the Antuino jumps there." }
            };
        }

        public override void Shown() { if (current == 0 && !Busy) FindPorts(); }

        private void Go(int index)
        {
            if (index < 0 || index >= steps.Count) return;
            current = index;
            Step s = steps[current];
            title.Text = "Step " + (current + 1) + ": " + s.Title;
            instructions.Text = s.Instructions;
            action.Text = s.Action;
            extra.Controls.Clear();
            extra.Visible = s.Extra != null;
            if (s.Extra != null) extra.Controls.Add(s.Extra);
            bar.Value = 0;
            FitInstructions();
            Say("");
            ShowChecks();
            BusyChanged();
        }

        private void ShowChecks()
        {
            checks.SuspendLayout();
            foreach (Control c in checks.Controls.Cast<Control>().ToList()) c.Dispose();
            foreach (KeyValuePair<bool, string> c in steps[current].Checks)
                checks.Controls.Add(Theme.Label((c.Key ? "\u2713  " : "\u2717  ") + c.Value, null, c.Key ? Theme.Good : Theme.Bad));
            checks.ResumeLayout();
        }

        private void Check(bool ok, string text)
        {
            steps[current].Checks.Add(new KeyValuePair<bool, string>(ok, text));
            ShowChecks();
        }

        protected override void BusyChanged()
        {
            Step s = steps[current];
            action.Enabled = !Busy;
            cancel.Visible = Busy && current <= 1;
            extra.Enabled = !Busy;
            back.Enabled = !Busy && current > 0;
            skip.Visible = s.CanSkip && !s.Done;
            skip.Enabled = !Busy;
            next.Enabled = !Busy && s.Done && current < steps.Count - 1;
            next.Visible = current < steps.Count - 1;
            trim.Enabled = !Busy && !double.IsNaN(trimLoss);
            for (int i = 0; i < stepLabels.Length; i++)
            {
                bool here = i == current;
                stepLabels[i].BackColor = here ? Theme.Pale : Color.White;
                stepLabels[i].Font = here ? Theme.Strong : Theme.Normal;
                stepLabels[i].ForeColor = steps[i].Done ? Theme.Good : here ? Theme.Navy : Theme.Dim;
                stepLabels[i].Text = (steps[i].Done ? "\u2713" : (i + 1).ToString()) + "   " + steps[i].Title + (steps[i].Skipped && !steps[i].Done ? " (skipped)" : "");
            }
        }

        private async Task RunStep()
        {
            Step s = steps[current];
            s.Checks.Clear();
            s.Done = false;
            s.Skipped = false;
            bar.Value = 0;
            ShowChecks();
            stop = new CancellationTokenSource();
            bool ok = await Guard(s.Work);
            if (!ok) return;
            s.Done = s.Checks.Count > 0 && s.Checks.All(c => c.Key);
            BusyChanged();
            if (s.Done) Say(current < steps.Count - 1 ? "Step passed. Press Next step." : "All done. The report is saved.");
        }

        private IProgress<string> TextProgress(int parts)
        {
            int n = 0;
            return new Progress<string>(t => { if (!Busy) return; Say(t + "..."); bar.Value = Math.Min(100, n++ * 100 / parts); });
        }

        // ---- step 1 ----

        private void FindPorts()
        {
            List<PortInfo> found = PortFinder.List();
            ports.Items.Clear();
            foreach (PortInfo p in found) ports.Items.Add(p);
            List<PortInfo> likely = found.FindAll(p => p.LooksLikeAntuino);
            if (likely.Count == 1) ports.SelectedItem = likely[0];
            else ports.Text = "";
            Say(likely.Count == 1 ? "Found the Antuino's USB chip on " + likely[0].Port + "."
                : likely.Count > 1 ? "More than one CH340 device is connected. Unplug the others or choose the right one."
                : "No CH340 device found. Check the cable and the power switch. If it stays away, use Install USB driver.", likely.Count != 1);
        }

        private void InstallDriver()
        {
            string inf = Path.Combine(AppInfo.DriverFolder, "CH341SER.INF");
            if (!File.Exists(inf)) { Say("The driver files are missing. Please install this program again.", true); return; }
            string tool = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32", "pnputil.exe");
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo(tool, "/add-driver " + Programmer.Quote(inf) + " /install") { Verb = "runas", UseShellExecute = true })) { }
                Say("Windows is installing the driver. Unplug the Antuino, plug it in again, then press Find again.");
            }
            catch (System.ComponentModel.Win32Exception e) { Say("The driver was not installed: " + e.Message, true); }
        }

        private async Task ConnectStep()
        {
            var chosen = ports.SelectedItem as PortInfo;
            string port = chosen != null && ports.Text == chosen.ToString() ? chosen.Port : ports.Text.Trim();
            if (!PortFinder.IsValidName(port)) throw new InvalidDataException("Choose the port of the Antuino first.");
            if ((chosen == null || !chosen.LooksLikeAntuino) && MessageBox.Show(this, port + " does not look like an Antuino. If it belongs to a transceiver, opening it can key the transmitter.\n\nUse it anyway?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { Say("Nothing was opened."); return; }
            Check(true, "Port " + port + " chosen");
            await Session.Link.CloseAsync();
            Session.RaiseLinkChanged();
            Say("Asking the chip who it is...");
            Session.BootSpeed = await Session.Programmer.ProbeAsync(port, stop.Token);
            Session.Port = port;
            backupAccepted = false;
            foreach (Step s in steps.Skip(1)) { s.Done = false; s.Checks.Clear(); }
            Check(true, "ATmega328P answered at " + Session.BootSpeed + " baud");
        }

        // ---- step 2 ----

        private async Task BackupStep()
        {
            backupAccepted = false;
            NeedPort();
            await Session.Link.CloseAsync();
            Backup b = await Backup.CreateAsync(Session.Programmer, Session.Port, Session.BootSpeed, TextProgress(5), stop.Token);
            bar.Value = 100;
            Session.LastBackup = b;
            Check(true, "Both passes are the same");
            Check(b.Kind != FirmwareKind.Unknown, b.Kind == FirmwareKind.OldV2 ? "Original Antuino v2 firmware recognised" : b.Kind == FirmwareKind.Upgraded ? "This Antuino is already upgraded, so this will refresh it"
                : "This is not Antuino v2 firmware. The upgrade is only for units with the graphical screen, so it stops here.");
            Check(true, b.EepromReadable ? "Calibration memory saved" : "This bootloader cannot copy the calibration memory. The upgrade does not write to it, so it stays safe in the unit.");
            Check(true, "Saved in " + b.Folder);
            backupAccepted = b.Kind != FirmwareKind.Unknown;
        }

        private void NeedPort() { if (Session.BootSpeed == 0) throw new InvalidOperationException("Please do step 1 first."); }

        // ---- step 3 ----

        private async Task InstallStep()
        {
            NeedPort();
            if (!backupAccepted) throw new InvalidOperationException("Please make a backup in step 2 first.");
            IntelHex firmware = IntelHex.Load(AppInfo.FirmwarePath, Chip.FlashBytes);
            bool good = firmware.UsedLength > 0 && firmware.UsedLength <= Chip.ProgramBytes && firmware.ContainsText(Chip.NewFirmwareMark);
            Check(good, good ? "New firmware file is complete, " + firmware.UsedLength.ToString("N0") + " bytes" : "The new firmware file is damaged. Install this program again.");
            if (!good) return;
            await Session.Link.CloseAsync();
            Session.RaiseLinkChanged();
            Say("Writing and checking the new firmware. Do not unplug...");
            bar.Style = ProgressBarStyle.Marquee;
            Session.Writing = true;
            try { await Session.Programmer.WriteFlashAsync(Session.Port, Session.BootSpeed, Path.GetDirectoryName(AppInfo.FirmwarePath), AppInfo.FirmwareFile); }
            finally { Session.Writing = false; bar.Style = ProgressBarStyle.Continuous; }
            bar.Value = 70;
            Check(true, "Written and verified byte by byte");
            await Connect();
            Check(Session.Link.FirmwareVersion == AppInfo.FirmwareVersion, "The Antuino started and reports version " + Session.Link.FirmwareVersion);
            CalibrationState c = await Session.Link.ReadCalibrationAsync();
            Check(c.CrystalHz > 26900000 && c.CrystalHz < 27100000, "Frequency calibration carried over, crystal " + c.CrystalHz.ToString("N0") + " Hz");
            Reading r = await Session.Link.ReadAsync(CancellationToken.None);
            Check(r.SupplyVolts > 4.2 && r.SupplyVolts < 5.6, "Supply voltage " + r.SupplyVolts.ToString("0.00") + " V");
            bar.Value = 100;
        }

        // ---- steps 4 and 5 ----

        private async Task CalibrateStep(bool withShort)
        {
            await Connect();
            CalibrationState before = await Session.Link.ReadCalibrationAsync();
            Say("Measuring, please wait...");
            await Session.Link.CalibrateAsync(withShort, new Progress<int>(n => bar.Value = Math.Min(100, n * 100 / DeviceLink.CalibrationPoints)));
            CalibrationState now = await Session.Link.ReadCalibrationAsync();
            Check(now.Source == (withShort ? 2 : 1), "The Antuino saved the calibration");
            if (withShort) return;
            double drop = before.OpenLevelsMv[2] - now.OpenLevelsMv[2];
            Check(drop < 150, drop < 150 ? "Levels agree with the earlier calibration" : "The level is " + (drop / 25).ToString("0") + " dB below the earlier calibration. Something may still be connected to RF IN. Check and measure again.");
        }

        // ---- step 6 ----

        private static readonly uint[] CheckHz = { 3600000, 7100000, 14200000, 21200000, 28500000 };
        private static readonly double[] Ohms = { 50, 100, 150, 25 };

        private async Task CheckStep()
        {
            trimLoss = double.NaN;
            double ohms = Ohms[load.SelectedIndex], want = ohms >= 50 ? ohms / 50 : 50 / ohms, slack = want < 1.5 ? 0.2 : want * 0.12, sum = 0;
            await Connect();
            await Session.Link.SetModeAsync(MeasureMode.Swr);
            foreach (uint hz in CheckHz)
            {
                await Session.Link.SetFrequencyAsync(hz);
                Reading r = await Session.Link.ReadAsync(CancellationToken.None);
                sum += r.Value;
                Check(Math.Abs(r.Swr - want) <= slack, (hz / 1e6).ToString("0.0") + " MHz: SWR " + r.Swr.ToString("0.00") + ", expected " + want.ToString("0.0") + (r.Interference ? ", outside signal present" : ""));
                bar.Value += 100 / CheckHz.Length;
            }
            if (ohms == 100) trimLoss = sum / CheckHz.Length;
        }

        private async Task TrimAsync()
        {
            CalibrationState c = await Session.Link.ReadCalibrationAsync();
            double wanted = c.Scale * Rf.LossFromSwr(2) / trimLoss;
            trimLoss = double.NaN;
            if (wanted < 800 || wanted > 1250) throw new InvalidDataException("The reading is too far off for a trim. Check the resistor and repeat the open and short steps.");
            await Session.Link.SetScaleAsync((int)Math.Round(wanted));
            Say("Trimmed by " + ((wanted / c.Scale - 1) * 100).ToString("+0.0;-0.0") + " %. Measure the resistor again to confirm.");
        }

        // ---- step 7 ----

        private Task FinishStep()
        {
            var lines = new List<string> { AppInfo.Name + " " + AppInfo.Version + ", firmware " + AppInfo.FirmwareVersion, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), "" };
            foreach (Step s in steps)
            {
                lines.Add(s.Title + ": " + (s.Done ? "passed" : s.Skipped ? "skipped" : s == steps[current] ? "done" : "not done"));
                lines.AddRange(s.Checks.Select(c => (c.Key ? "   [ok]  " : "   [!!]  ") + c.Value));
            }
            Directory.CreateDirectory(AppInfo.DataFolder);
            string path = Path.Combine(AppInfo.DataFolder, "Upgrade report " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".txt");
            File.WriteAllLines(path, lines);
            Check(true, "Report saved as " + path);
            return Task.FromResult(0);
        }
    }
}
