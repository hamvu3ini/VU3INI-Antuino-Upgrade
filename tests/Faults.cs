// Things going wrong: foreign firmware, an install killed halfway, the cable pulled during a sweep.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Vu3ini.Antuino.Core;

public static class Faults
{
    private static int bad;
    private static void Ok(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) bad++; }
    public static int Main(string[] a) { Run(a[0], a[1]).Wait(); Console.WriteLine(bad + " failed"); return bad; }

    private static async Task Run(string port, string control)
    {
        var p = new Programmer(); CancellationToken none = CancellationToken.None; var quiet = new Progress<string>(t => { });
        Backup foreign = await Backup.CreateAsync(p, port, 57600, quiet, none);
        Ok(foreign.Kind == FirmwareKind.Unknown, "foreign firmware is recognised as such");
        try { await foreign.RestoreAsync(p, port, 57600, quiet); Ok(false, "foreign backup accepted"); } catch (InvalidDataException) { Ok(true, "foreign backup cannot be restored"); }
        File.AppendAllText(Path.Combine(foreign.Folder, "flash.hex"), "\n"); Ok(Backup.LoadAll().Count == 0, "a changed backup is left out of the list");
        var cancel = new CancellationTokenSource(2500);
        try { await Backup.CreateAsync(p, port, 57600, quiet, cancel.Token); Ok(false, "cancel ignored"); } catch (OperationCanceledException) { Ok(!Directory.GetDirectories(AppInfo.BackupFolder, "*unfinished").Any(), "a stopped backup leaves nothing behind"); }

        string folder = Path.GetDirectoryName(AppInfo.FirmwarePath);
        Task write = p.WriteFlashAsync(port, 57600, folder, AppInfo.FirmwareFile);
        await Task.Delay(4000);
        Process.Start("pkill", "-9 -x avrdude").WaitForExit();
        try { await write; Ok(false, "killed install reported as good"); } catch (ProgrammerException e) { Ok(true, "killed install is reported: " + e.Message); }
        await Task.Delay(500);
        Ok(await p.ProbeAsync(port, none) == 57600, "the Antuino still answers after a half-written program");
        await p.WriteFlashAsync(port, 57600, folder, AppInfo.FirmwareFile); Ok(true, "second install succeeds");
        using (var link = new DeviceLink())
        {
            await link.OpenAsync(port, none); Ok(link.FirmwareVersion == AppInfo.FirmwareVersion, "and the new firmware runs");
            var busy = new DeviceLink();
            Task<Sweep> sweep = link.SweepAsync(MeasureMode.Swr, 7000000, 1000, 1001, new Progress<int>(n => { }), none);
            await Task.Delay(2000); File.AppendAllText(control, "quit\n");
            var watch = Stopwatch.StartNew();
            try { await sweep; Ok(false, "sweep finished without a cable"); } catch (DeviceException e) { Ok(watch.Elapsed.TotalSeconds < 10, "pulled cable is noticed: " + e.Message); }
            try { await link.ReadAsync(none); Ok(false, "read without a cable"); } catch (DeviceException) { Ok(true, "later commands fail cleanly"); }
            busy.Dispose();
        }
    }
}
