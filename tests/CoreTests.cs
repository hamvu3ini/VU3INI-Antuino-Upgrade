// Tests of the app's core without hardware. Build and run: see run_core_tests.sh
using System;
using System.IO;
using System.Linq;
using System.Text;
using Vu3ini.Antuino.Core;
using Vu3ini.Antuino.UI;

public static class CoreTests
{
    private static int passed, failed;
    private static void Ok(bool ok, string name) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL " + name); } }
    private static void Near(double a, double b, double tol, string name) { Ok(Math.Abs(a - b) <= tol, name + " got " + a + " wanted " + b); }
    private static void Throws<T>(Action a, string name) where T : Exception
    {
        try { a(); Ok(false, name + " did not fail"); } catch (T) { Ok(true, name); } catch (Exception e) { Ok(false, name + " threw " + e.GetType().Name); }
    }
    private static string Temp(string text) { string p = Path.GetTempFileName(); File.WriteAllText(p, text); return p; }

    public static int Main(string[] args)
    {
        Hex(args[0]); Arguments(); Ports(); Maths(); Sweeps(); Beams(); Sound(); CorruptBackups();
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed;
    }

    private static void Hex(string firmware)
    {
        IntelHex h = IntelHex.Load(firmware, Chip.FlashBytes);
        Ok(h.ContainsText(Chip.NewFirmwareMark) && h.UsedLength < Chip.ProgramBytes, "firmware loads");
        string copy = Path.GetTempFileName();
        h.Save(copy, h.UsedLength);
        Ok(IntelHex.Load(copy, Chip.FlashBytes).Data.SequenceEqual(h.Data), "hex round trip");
        string all = File.ReadAllText(firmware);
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(""), 64), "empty file");
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(all.Substring(0, all.Length / 2)), Chip.FlashBytes), "cut file");
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(":0100000001FE\n:00000001FE"), 64), "bad end checksum");
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(":0100000001FF\n:00000001FF"), 64), "bad checksum");
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(":0100400001BE\n:00000001FF"), 64), "outside memory");
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(":ZZ00400001BE\n:00000001FF"), 64), "not hex");
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(":00000004FC\n:00000001FF"), 64), "short address record");
        Throws<InvalidDataException>(() => IntelHex.Load(Temp(new string('x', 2000000)), 64), "huge file");
        var rnd = new Random(3);
        for (int i = 0; i < 300; i++)
        {
            char[] c = all.Substring(0, 3000).ToCharArray(); c[rnd.Next(c.Length)] = (char)rnd.Next(32, 127);
            try { IntelHex.Load(Temp(new string(c) + "\n:00000001FF"), Chip.FlashBytes); } catch (InvalidDataException) { } catch (Exception e) { Ok(false, "fuzz " + e.GetType().Name); }
        }
        Ok(h.First(100).Data.Length == 100, "cut to program area");
    }

    private static void Arguments()
    {
        Ok(Programmer.Quote("abc") == "abc", "plain argument");
        Ok(Programmer.Quote("a b") == "\"a b\"", "space");
        Ok(Programmer.Quote("C:\\a b\\") == "\"C:\\a b\\\\\"", "trailing slash");
        Ok(Programmer.Quote("a\"b") == "\"a\\\"b\"", "quote mark");
        Ok(Programmer.Quote("") == "\"\"", "empty");
    }

    private static void Ports()
    {
        foreach (string good in new[] { "COM1", "COM6", "COM256" }) Ok(PortFinder.IsValidName(good), good);
        foreach (string bad in new[] { null, "", "COM", "COM1234", "COM6 & calc", "COM6\"", "..\\x", "net:evil:1", "/dev/../etc/passwd", "usb", "COM6\n" }) Ok(!PortFinder.IsValidName(bad), "refuse " + bad);
    }

    private static void Maths()
    {
        Near(Rf.SwrFromLoss(9.5424), 2, .001, "SWR 2"); Near(Rf.SwrFromLoss(6.0206), 3, .001, "SWR 3"); Near(Rf.SwrFromLoss(0), 99.9, 0, "SWR open");
        Near(Rf.LossFromSwr(2), 9.5424, .001, "loss of SWR 2"); Near(Rf.SwrFromLoss(-5), 99.9, 0, "negative loss");
        Near(Coax.All[0].Loss(100, 30.48), 4.9, .15, "RG-58 100 ft at 100 MHz"); Near(Coax.All[4].Loss(100, 30.48), 1.25, .05, "LMR-400 100 ft at 100 MHz");
        Near(Rf.AtAntenna(20, 3), 14, 1e-9, "cable correction"); Near(Rf.AtAntenna(3, 3), 0, 0, "cable correction floor");
        Near(Rf.QuarterWaveMetres(10, .66), 4.9466, .001, "quarter wave"); Near(Rf.VelocityFactor(10, 4.9466), .66, .001, "velocity factor");
    }

    private static double AntennaLoss(double mhz)
    {
        double x = 50 * 12 * (mhz / 7.1 - 7.1 / mhz), g2 = (x * x) / (100 * 100 + x * x);
        return -10 * Math.Log10(Math.Max(g2, 1e-6));
    }

    private static void Sweeps()
    {
        var s = new Sweep(MeasureMode.Swr, 6.5e6, 1e4, Enumerable.Range(0, 121).Select(i => AntennaLoss(6.5 + i * .01)).ToArray());
        Dip d = Rf.Resonance(s);
        Near(d.CentreMHz, 7.1, .011, "resonance"); Near(d.WidthKHz, 418, 12, "2:1 bandwidth");
        string p = Path.Combine(Path.GetTempPath(), "\u0985\u09b8\u09ae & test.csv");
        s.SaveCsv(p); Sweep r = Sweep.LoadCsv(p);
        Ok(r.Count == 121 && r.Mode == MeasureMode.Swr && Math.Abs(r.Values[60] - s.Values[60]) < .006 && r.SameRange(s), "CSV round trip with an Assamese file name");
        foreach (string bad in new[] { "", "hello", "# VU3INI Antuino Upgrade,Swr\nfrequency_hz,value_db,swr\n1,2\n3,4\n", "# VU3INI Antuino Upgrade,99\nfrequency_hz,value_db,swr\n1,2,3\n3,4,5\n", "# VU3INI Antuino Upgrade,Swr\nfrequency_hz,value_db,swr\n5,NaN,\n6,1,\n", "# VU3INI Antuino Upgrade,Swr\nfrequency_hz,value_db,swr\n5,1,\n5,1,\n" })
            Throws<InvalidDataException>(() => Sweep.LoadCsv(Temp(bad)), "bad CSV");
        var edge = new Sweep(MeasureMode.Swr, 1e6, 1e4, Enumerable.Range(0, 50).Select(i => (double)i).ToArray());
        Ok(double.IsNaN(Rf.Resonance(edge).WidthKHz), "resonance at the edge");
        Throws<InvalidOperationException>(() => s.Minus(edge), "different reference");
        // open cable, 5 m, velocity factor 0.66: first dip at 9.893 MHz
        var stub = new Sweep(MeasureMode.Network, 1e6, 1e5, Enumerable.Range(0, 400).Select(i => { double th = 2 * Math.PI * (1 + i * .1) * 5 / (299.792458 * .66), z = 50 / Math.Tan(th); return 20 * Math.Log10(Math.Sqrt((1 + 4 * z * z) / (51.0 * 51 + 4 * z * z)) + 1e-3); }).ToArray());
        Near(Rf.FirstDipMHz(stub), 9.893, .11, "cable dip");
        Ok(double.IsNaN(Rf.FirstDipMHz(new Sweep(MeasureMode.Network, 1e6, 1e5, new double[200]))), "no dip in a flat line");
        // crystal: Rm 20, Lm 15 mH, fs 10 MHz
        var x = new Sweep(MeasureMode.Network, 9.998e6, 10, Enumerable.Range(0, 401).Select(i => { double f = 9.998e6 + 10 * i, xs = 4 * Math.PI * .015 * (f - 1e7); return -10 * Math.Log10((120.0 * 120 + xs * xs) / 1e4); }).ToArray());
        CrystalResult c = Rf.Crystal(x);
        Near(c.SeriesMHz, 10, 1e-5, "crystal frequency"); Near(c.ResistanceOhm, 20, .5, "crystal Rm"); Near(c.MotionalMh, 15, .4, "crystal Lm"); Near(c.Q, 2 * Math.PI * 1e7 * .015 / 20, 1500, "crystal Q");
        Ok(Rf.Crystal(edge) == null, "crystal at the edge");
        Near(s.WithoutCable(Coax.All[0], 20).Values[60], Math.Max(0, s.Values[60] - 2 * Coax.All[0].Loss(7.1, 20)), .001, "sweep cable correction");
    }

    private static void Beams()
    {
        var pts = Enumerable.Range(0, 24).Select(i => i * 15.0).Select(a => { double c = Math.Cos((a - 45) * Math.PI / 180), g = (.6 + .4 * c) * (.6 + .4 * c) * (c > 0 ? 1 : .5); return new BeamPoint { Heading = a, Dbm = -40 + 20 * Math.Log10(Math.Max(.01, g)) }; }).ToList();
        BeamResult r = Beam.Analyse(pts);
        Near(r.PeakHeading, 45, 0, "beam peak"); Near(r.FrontToBack, 33.98, .1, "front to back"); Ok(r.Width > 60 && r.Width < 130, "beam width " + r.Width);
        Ok(Beam.Analyse(new BeamPoint[0]) == null, "no points"); Ok(double.IsNaN(Beam.Analyse(pts.Take(3)).FrontToBack), "no back reading");
    }

    private static void Sound()
    {
        Ok(Beeper.ToneFor(1) == 11 && Beeper.ToneFor(99) == 0 && Beeper.ToneFor(2) > Beeper.ToneFor(3), "tones rise as SWR falls");
        byte[] w = Beeper.Wave(600).ToArray(); Ok(Encoding.ASCII.GetString(w, 0, 4) == "RIFF" && BitConverter.ToInt32(w, 4) == w.Length - 8, "wave header");
    }

    private static void CorruptBackups()
    {
        string f = Path.Combine(Path.GetTempPath(), "b" + Guid.NewGuid()); Directory.CreateDirectory(f);
        Throws<InvalidDataException>(() => Backup.Load(f), "empty backup folder"); Throws<InvalidDataException>(() => Backup.Import(f), "import of an empty folder");
    }
}
