using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vu3ini.Antuino.Core
{
    public sealed class ProgrammerException : Exception
    {
        public ProgrammerException(string message) : base(message) { }
    }

    /// <summary>Talks to the Antuino's bootloader through the bundled avrdude.</summary>
    public sealed class Programmer
    {
        private static readonly int[] Speeds = { 57600, 115200 };   // old Nano bootloader first
        private const int ProbeSeconds = 25;
        private const int TransferSeconds = 180;

        private readonly string exe;
        private readonly string config;

        public Programmer()
        {
            string folder = Path.Combine(AppInfo.ProgramFolder, "tools");
            bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
            exe = Path.Combine(folder, windows ? "avrdude.exe" : "avrdude");
            config = Path.Combine(folder, "avrdude.conf");
        }

        /// <summary>Finds the bootloader speed. Reads the chip's signature and changes nothing.</summary>
        public async Task<int> ProbeAsync(string port, CancellationToken stop)
        {
            string last = "";
            foreach (int speed in Speeds)
            {
                Result r = await RunAsync(port, speed, AppInfo.ProgramFolder, ProbeSeconds, stop, "-n");
                if (r.Ok) return speed;
                last = r.Output;
            }
            throw new ProgrammerException(Explain(last, port));
        }

        public Task ReadFlashAsync(string port, int speed, string folder, string file, CancellationToken stop)
        {
            return TransferAsync(port, speed, folder, stop, "-n", "-U", "flash:r:" + file + ":i");
        }

        public Task ReadEepromAsync(string port, int speed, string folder, string file, CancellationToken stop)
        {
            return TransferAsync(port, speed, folder, stop, "-n", "-U", "eeprom:r:" + file + ":i");
        }

        /// <summary>Writes and verifies. Cannot be cancelled, a half-written program is worse than a wait.</summary>
        public Task WriteFlashAsync(string port, int speed, string folder, string file)
        {
            return TransferAsync(port, speed, folder, CancellationToken.None, "-D", "-U", "flash:w:" + file + ":i");
        }

        public Task WriteEepromAsync(string port, int speed, string folder, string file)
        {
            return TransferAsync(port, speed, folder, CancellationToken.None, "-D", "-U", "eeprom:w:" + file + ":i");
        }

        private async Task TransferAsync(string port, int speed, string folder, CancellationToken stop, params string[] extra)
        {
            Result r = await RunAsync(port, speed, folder, TransferSeconds, stop, extra);
            if (!r.Ok) throw new ProgrammerException(Explain(r.Output, port));
        }

        private sealed class Result { public bool Ok; public string Output; }

        private async Task<Result> RunAsync(string port, int speed, string folder, int seconds, CancellationToken stop, params string[] extra)
        {
            if (!PortFinder.IsValidName(port)) throw new ProgrammerException("The port name is not valid.");
            if (!File.Exists(exe)) throw new ProgrammerException("avrdude is missing. Please install " + AppInfo.Name + " again.");
            string[] args = { "-C", config, "-p", Chip.Part, "-c", "arduino", "-P", port, "-b", speed.ToString() };
            var info = new ProcessStartInfo(exe, string.Join(" ", args.Concat(extra).Select(Quote)))
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            var output = new StringBuilder();
            using (var process = new Process { StartInfo = info })
            {
                DataReceivedEventHandler keep = (s, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                process.OutputDataReceived += keep;
                process.ErrorDataReceived += keep;
                process.Start();
                process.BeginErrorReadLine();
                process.BeginOutputReadLine();
                bool finished = await Task.Run(() => WaitFor(process, seconds, stop));
                if (!finished) Kill(process);
                stop.ThrowIfCancellationRequested();
                string text;
                lock (output) text = output.ToString();
                Log.Write("avrdude " + string.Join(" ", extra) + " at " + speed + (finished ? ", exit " + process.ExitCode : ", timed out") + Environment.NewLine + text);
                return new Result { Ok = finished && process.ExitCode == 0, Output = finished ? text : "timeout" };
            }
        }

        private static bool WaitFor(Process process, int seconds, CancellationToken stop)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end && !stop.IsCancellationRequested)
                if (process.WaitForExit(100))
                {
                    process.WaitForExit();     // lets the last lines of output arrive
                    return true;
                }
            return false;
        }

        private static void Kill(Process process)
        {
            try { process.Kill(); process.WaitForExit(2000); }
            catch (InvalidOperationException) { /* it ended by itself in the meantime */ }
            catch (System.ComponentModel.Win32Exception e) { Log.Write("Could not stop avrdude: " + e.Message); }
        }

        /// <summary>Quotes one argument the way Windows programs split their command line.</summary>
        public static string Quote(string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return arg;
            var b = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                b.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            return b.Append('\\', slashes * 2).Append('"').ToString();
        }

        private static string Explain(string output, string port)
        {
            string t = output.ToLowerInvariant();
            if (t.Contains("access is denied") || t.Contains("busy"))
                return port + " is in use by another program. Close the Arduino IDE or any serial monitor and try again.";
            if (t.Contains("cannot open") || t.Contains("can't open") || t.Contains("unable to open") || t.Contains("no such file"))
                return port + " could not be opened. Check the USB cable, then press Find again.";
            if (t.Contains("verification") || t.Contains("mismatch") || t.Contains("verify"))
                return "The copy on the Antuino does not match. Nothing is lost, please try this step again.";
            if (t.Contains("signature")) return "The device on " + port + " is not an ATmega328P, so it is not an Antuino.";
            return "The Antuino on " + port + " did not answer. Check that the port is right and the unit is switched on, unplug and replug the USB cable, then try again.";
        }
    }
}
