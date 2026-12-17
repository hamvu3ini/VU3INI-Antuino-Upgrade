using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Vu3ini.Antuino.Core
{
    public enum MeasureMode { Swr = 0, Power = 1, Network = 2 }

    public sealed class Reading
    {
        public uint Hz;
        public MeasureMode Mode;
        public double Value;        // return loss in dB, or dBm
        public bool Interference;
        public double SupplyVolts;
        public double Swr { get { return Rf.SwrFromLoss(Value); } }
    }

    public sealed class CalibrationState
    {
        public int Source;          // 0 imported, 1 open, 2 open and short
        public int CrystalHz;
        public int Scale;
        public bool ImageRejection;
        public double[] OpenLevelsMv;
    }

    public sealed class DeviceException : Exception
    {
        public DeviceException(string message) : base(message) { }
    }

    /// <summary>USB connection to an upgraded Antuino. One command runs at a time, off the window's thread.</summary>
    public sealed class DeviceLink : IDisposable
    {
        private const int Speed = 57600;
        private const int StartSeconds = 10;     // bootloader wait plus splash screen
        private const int MaxReply = 80;         // longer lines are noise, except the calibration list

        private readonly SemaphoreSlim turn = new SemaphoreSlim(1, 1);
        private SerialChannel port;

        public bool IsOpen { get { return port != null; } }
        public string FirmwareVersion { get; private set; }
        public string PortName { get; private set; }

        public async Task OpenAsync(string name, CancellationToken stop)
        {
            if (!PortFinder.IsValidName(name)) throw new DeviceException("Choose the Antuino's port first.");
            await turn.WaitAsync(stop);
            try { await Task.Run(() => Open(name, stop)); }
            finally { turn.Release(); }
        }

        private void Open(string name, CancellationToken stop)
        {
            Close();
            SerialChannel p = null;
            try
            {
                p = SerialChannel.Open(name, Speed);
                DateTime end = DateTime.UtcNow.AddSeconds(StartSeconds);
                while (DateTime.UtcNow < end)
                {
                    stop.ThrowIfCancellationRequested();
                    p.Send("\n?\n");
                    string id = ReadUntilId(p);
                    if (id == null) continue;
                    Thread.Sleep(200);
                    p.Discard();
                    FirmwareVersion = id;
                    PortName = name;
                    port = p;
                    return;
                }
                throw new DeviceException("No upgraded Antuino answered on " + name + ". If it still has the old firmware, use the Upgrade page first.");
            }
            catch (UnauthorizedAccessException) { throw new DeviceException(name + " is in use by another program."); }
            catch (IOException e) { Log.Write("Open " + name + ": " + e.Message); throw new DeviceException(name + " could not be opened. Check the USB cable."); }
            finally { if (p != null && port != p) p.Dispose(); }
        }

        private static string ReadUntilId(SerialChannel p)
        {
            for (int i = 0; i < 4; i++)
            {
                string line = p.ReadLine();
                if (line == null) continue;
                string[] f = line.Split(',');
                if (f.Length == 3 && f[0] == "ID" && f[1] == Chip.NewFirmwareMark && f[2].Length < 12) return f[2];
            }
            return null;
        }

        /// <summary>Sends a command and hands over each reply line until <paramref name="done"/> says it was the last.</summary>
        private async Task<string> AskAsync(string command, int timeoutMs, Func<string, bool> done, CancellationToken stop)
        {
            await turn.WaitAsync(stop);
            try { return await Task.Run(() => Ask(command, timeoutMs, done, stop)); }
            finally { turn.Release(); }
        }

        private string Ask(string command, int timeoutMs, Func<string, bool> done, CancellationToken stop)
        {
            if (!IsOpen) throw new DeviceException("The Antuino is not connected.");
            try
            {
                port.Discard();
                port.Send(command + "\n");
                DateTime quietUntil = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                bool stopping = false;
                while (DateTime.UtcNow < quietUntil)
                {
                    if (stop.IsCancellationRequested && !stopping) { stopping = true; port.Send("X\n"); quietUntil = DateTime.UtcNow.AddSeconds(2); }
                    string line = port.ReadLine();
                    if (line == null) continue;
                    if (line.Length == 0 || line.Length > MaxReply && command[0] != 'G') continue;
                    if (line == "S,STOPPED") { port.Discard(); throw new OperationCanceledException(); }
                    if (line.StartsWith("ERR,", StringComparison.Ordinal)) throw new DeviceException(Explain(line.Substring(4)));
                    if (!stopping) quietUntil = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                    if (done(line)) return line;
                }
                if (stopping) throw new OperationCanceledException();
                throw new DeviceException("The Antuino stopped answering. Check the USB cable and connect again.");
            }
            catch (IOException) { Close(); throw new DeviceException("The USB connection was lost."); }
            catch (UnauthorizedAccessException) { Close(); throw new DeviceException("The USB connection was lost."); }
        }

        private static string Explain(string code)
        {
            switch (code)
            {
                case "WEAK": return "The signal is too weak. Remove everything from RF IN except what this step asks for, and try again.";
                case "MISMATCH": return "The short does not look like a short. Check that it is fitted tightly on RF IN and try again.";
                case "OPENFIRST": return "Do the open step again before the short step.";
                case "RANGE": return "That value is outside what the Antuino can do.";
                default: return "The Antuino did not accept the command (" + new string(code.Where(char.IsLetter).Take(12).ToArray()) + ").";
            }
        }

        private static long[] Numbers(string line, int count)
        {
            string[] f = line.Split(',');
            var n = new long[f.Length - 1];
            for (int i = 0; i < n.Length; i++)
                if (!long.TryParse(f[i + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n[i]))
                    throw new DeviceException("The Antuino sent an unreadable reply.");
            if (n.Length != count) throw new DeviceException("The Antuino sent an incomplete reply.");
            return n;
        }

        private Task SetAsync(char command, long value)
        {
            return AskAsync(command + value.ToString(CultureInfo.InvariantCulture), 4000, l => l == "OK", CancellationToken.None);
        }

        public Task SetFrequencyAsync(uint hz) { return SetAsync('F', hz); }
        public Task SetModeAsync(MeasureMode mode) { return SetAsync('M', (int)mode); }
        public Task SetBandAsync(int band) { return SetAsync('B', band); }
        public Task SetScaleAsync(int scale) { return SetAsync('K', scale); }
        public Task SetCrystalAsync(int hz) { return SetAsync('T', hz); }
        public Task SetImageRejectionAsync(bool on) { return SetAsync('I', on ? 1 : 0); }

        public async Task<Reading> ReadAsync(CancellationToken stop)
        {
            string line = await AskAsync("R", 3000, l => l.StartsWith("R,", StringComparison.Ordinal), stop);
            long[] n = Numbers(line, 7);
            if (n[1] < 0 || n[1] > 2) throw new DeviceException("The Antuino sent an unreadable reply.");
            return new Reading { Hz = (uint)n[0], Mode = (MeasureMode)n[1], Value = n[2] / 100.0, Interference = n[4] != 0, SupplyVolts = n[5] / 1000.0 };
        }

        public async Task<CalibrationState> ReadCalibrationAsync()
        {
            string line = await AskAsync("G", 3000, l => l.StartsWith("G,", StringComparison.Ordinal), CancellationToken.None);
            long[] n = Numbers(line, 19);
            return new CalibrationState
            {
                Source = (int)n[0], CrystalHz = (int)n[1], Scale = (int)n[2], ImageRejection = n[3] != 0,
                OpenLevelsMv = n.Skip(4).Select(v => v / 10.0).ToArray()
            };
        }

        public const int CalibrationPoints = 15;

        public Task CalibrateAsync(bool withShort, IProgress<int> progress)
        {
            return AskAsync(withShort ? "CS" : "CO", 5000, line =>
            {
                if (line.StartsWith("C,", StringComparison.Ordinal)) progress.Report((int)Numbers(line, 3)[0] + 1);
                return line == "OK";
            }, CancellationToken.None);
        }

        /// <summary>Runs a sweep in the current mode.</summary>
        public async Task<Sweep> SweepAsync(MeasureMode mode, uint first, uint step, int count, IProgress<int> progress, CancellationToken stop)
        {
            var values = new List<double>(count);
            await SetModeAsync(mode);
            string command = string.Format(CultureInfo.InvariantCulture, "S{0},{1},{2}", first, step, count);
            await AskAsync(command, 4000, line =>
            {
                if (line == "S,END") return true;
                if (!line.StartsWith("D,", StringComparison.Ordinal)) return false;
                long[] n = Numbers(line, 2);
                if (n[0] != values.Count) throw new DeviceException("Part of the sweep was lost. Please run it again.");
                values.Add(n[1] / 100.0);
                progress.Report(values.Count);
                return false;
            }, stop);
            if (values.Count != count) throw new DeviceException("Part of the sweep was lost. Please run it again.");
            return new Sweep(mode, first, step, values.ToArray());
        }

        private void Close()
        {
            SerialChannel p = port;
            port = null;
            if (p == null) return;
            try { p.Dispose(); }
            catch (IOException e) { Log.Write("Closing the port: " + e.Message); }
            catch (UnauthorizedAccessException e) { Log.Write("Closing the port: " + e.Message); }
        }

        public async Task CloseAsync()
        {
            await turn.WaitAsync();
            try { Close(); }
            finally { turn.Release(); }
        }

        public void Dispose() { Close(); turn.Dispose(); }
    }
}
