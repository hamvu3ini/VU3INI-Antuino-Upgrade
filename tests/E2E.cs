// Drives the real window against the simulated Antuino. See run_e2e.sh
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;
using Vu3ini.Antuino.UI;

public static class E2E
{
    private static MainForm form;
    private static string shots, control;
    private static int bad;

    private static IEnumerable<Control> All(Control c) { foreach (Control k in c.Controls) { yield return k; foreach (Control q in All(k)) yield return q; } }
    private static T Get<T>(object o, string name)
    {
        for (Type t = o.GetType(); t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (f != null) return (T)f.GetValue(o); }
        throw new Exception("no field " + name);
    }
    private static Page Current { get { return Get<Page>(form, "shown"); } }
    private static string Message { get { return Get<Label>(Current, "message").Text; } }
    private static void Sim(string line) { File.AppendAllText(control, line + "\n"); }
    private static void Ok(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what + (ok ? "" : "   [" + Message + "]")); if (!ok) bad++; }

    private static async Task Click(string text, int seconds = 5)
    {
        Button b = All(form).OfType<Button>().FirstOrDefault(x => x.Text.Trim() == text && x.Visible && x.Enabled);
        if (b == null) { Ok(false, "button " + text + " is not available"); return; }
        b.PerformClick();
        await Task.Delay(100);
        DateTime end = DateTime.Now.AddSeconds(seconds);
        while (Current.Busy && DateTime.Now < end) await Task.Delay(50);
        Ok(!Current.Busy, text);
        await Task.Delay(150);
    }
    private static async Task Shot(string name)
    {
        await Task.Delay(500); form.Refresh(); await Task.Delay(300);
        using (Process p = Process.Start("import", "-window root " + shots + "/" + name + ".png")) p.WaitForExit();
    }
    private static bool Visible(string text) { return All(form).Any(c => c.Visible && c.Text.Contains(text)); }
    private static void ChoosePort(string port)
    {
        var c = Get<ComboBox>(Current, "ports"); c.Items.Clear();
        c.Items.Add(new PortInfo { Port = port, Description = "USB-SERIAL CH340", LooksLikeAntuino = true }); c.SelectedIndex = 0;
    }

    [STAThread]
    public static int Main(string[] a)
    {
        shots = a[0]; control = a[1];
        Application.EnableVisualStyles();
        Application.ThreadException += (s, e) => { Console.WriteLine("FAIL  unexpected " + e.Exception); bad++; };
        form = new MainForm();
        form.Shown += async (s, e) => { try { await Run(a[2], a[3]); } catch (Exception x) { Console.WriteLine("FAIL  " + x); bad++; } form.Close(); };
        Application.Run(form);
        Console.WriteLine(bad + " failed");
        return bad;
    }

    private static async Task Run(string port, string earlier)
    {
        await Task.Delay(800);
        Label footer = All(form).OfType<Label>().First(l => l.Name == "footer");
        Point at = form.PointToClient(footer.PointToScreen(Point.Empty));
        Ok(footer.Text == "By Sasanka Boruah -VU3INI" && at.X < 20 && at.Y > form.ClientSize.Height - 40, "footer at the bottom left");
        // a port that is not there
        ChoosePort("/dev/ttyNOTHERE"); await Click("Check the Antuino", 60); Ok(Message.Contains("could not be opened"), "missing port is explained: " + Message);
        Ok(!All(form).OfType<Button>().First(b => b.Text == "Next step").Enabled, "next step stays closed after a failure");
        ChoosePort(port); await Shot("1-connect"); await Click("Check the Antuino", 60); Ok(Visible("ATmega328P answered at 57600"), "chip found");
        await Click("Next step"); await Click("Make the backup", 120); Ok(Visible("Original Antuino v2 firmware recognised"), "backup made"); Ok(Visible("Calibration memory saved"), "calibration saved"); await Shot("2-backup");
        await Click("Next step"); await Shot("3-install"); await Click("Install the upgrade", 120); Ok(Visible("reports version 3.0.0"), "upgrade installed"); Ok(Visible("crystal 27,002,470"), "crystal calibration carried over"); await Shot("3-installed");
        await Click("Next step"); Sim("load open"); await Click("Measure open", 60); Ok(Visible("The Antuino saved the calibration"), "open calibration"); await Shot("4-open");
        await Click("Next step"); Sim("load r 50"); await Task.Delay(300); await Click("Measure short", 60); Ok(Message.Length > 0 && !Visible("The Antuino saved"), "wrong short refused: " + Message);
        Sim("load short"); await Task.Delay(300); await Click("Measure short", 60); Ok(Visible("The Antuino saved the calibration"), "short calibration");
        await Click("Next step"); Sim("load r 50"); await Task.Delay(300); await Click("Measure this resistor", 30); Ok(Message.StartsWith("Step passed"), "50 ohm check");
        Get<ComboBox>(Current, "load").SelectedIndex = 1; Sim("load r 112"); await Task.Delay(300); await Click("Measure this resistor", 30); await Shot("6-check");
        await Click("Trim with this 100 ohm resistor", 10); Ok(Message.StartsWith("Trimmed by"), "trim: " + Message); await Click("Measure this resistor", 30); Ok(Message.StartsWith("Step passed"), "passes after the trim");
        await Click("Next step"); await Click("Save the report"); Ok(Directory.GetFiles(AppInfo.DataFolder, "Upgrade report*").Length == 1, "report saved"); await Shot("7-finish");

        await Click("Measure"); Sim("load ant 7090000 48 14 0.2"); await Click("40m"); await Task.Delay(1500);
        Ok(Visible("7.150000 MHz"), "band button moved the Antuino"); await Click("Sweep", 60); Ok(Visible("Best SWR"), "sweep analysed: " + Get<Label>(Current, "result").Text);
        Sim("load ant 7200000 60 10 0.2"); await Click("Sweep", 60); await Task.Delay(1200); await Shot("8-measure");
        Get<ComboBox>(Current, "coax").SelectedIndex = 1; Get<NumericUpDown>(Current, "length").Value = 30; await Task.Delay(300); Ok(Visible("Best SWR"), "cable correction: " + Get<Label>(Current, "result").Text);
        Get<NumericUpDown>(Current, "points").Value = 1001; All(form).OfType<Button>().First(b => b.Text == "Sweep").PerformClick(); await Task.Delay(1500);
        await Click("Stop", 5); Ok(Message == "Stopped.", "sweep can be stopped");
        for (int i = 0; i < 13; i++) { await Click(Band.All[i].Name); await Task.Delay(900); Ok(Visible(Band.All[i].CentreMHz.ToString("0.000000") + " MHz"), "band " + Band.All[i].Name); }

        await Click("Tools"); Sim("dut thru 0"); await Click("Measure the straight link", 60); Sim("dut bpf 14200000 2000000 1.2"); await Task.Delay(300); await Click("Measure with the part", 60); Ok(Visible("-3 dB points: 13.2"), "filter: " + Get<Label>(Current, "result").Text); await Shot("9-filter");
        Get<ComboBox>(Current, "tool").SelectedIndex = 2; Sim("dut thru 0"); Get<NumericUpDown>(Current, "points").Value = 401; await Click("Measure the straight link", 60); Sim("dut stub 5 0.66"); await Task.Delay(300); await Click("Measure with the part", 60); Ok(Visible("Length 4.9") || Visible("Length 5.0"), "cable: " + Get<Label>(Current, "result").Text); await Shot("10-cable");

        await Click("Beam pattern"); for (int i = 0; i < 24; i++) { double c = Math.Cos((i * 15 - 60) * Math.PI / 180); Sim("noair"); Sim("air 14200000 " + (-45 + 20 * Math.Log10(Math.Max(.03, .55 + .45 * c))).ToString("0.0")); await Task.Delay(120); await Click("Record this heading", 20); }
        Ok(Visible("at 60 degrees"), "beam: " + Get<Label>(Current, "result").Text); await Shot("11-beam");

        await Click("Backups"); await Task.Delay(300); await Shot("12-backups"); Ok(Get<ListBox>(Current, "list").Items.Count == 1, "one backup listed");
        Backup.Import(earlier); Current.Shown(); Ok(Get<ListBox>(Current, "list").Items.Count == 2, "earlier backup folder added");
        Backup b0 = Backup.LoadAll()[0]; await Get<Session>(form, "session").Link.CloseAsync();
        await b0.RestoreAsync(new Programmer(), port, 57600, new Progress<string>(t => { })); Ok(true, "restore finished");
        await Click("Help"); await Shot("13-help");
    }
}
