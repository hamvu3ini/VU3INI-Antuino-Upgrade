using System;
using System.IO;
using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Vu3ini.Antuino.Core
{
    /// <summary>A text line connection over a serial port.</summary>
    public abstract class SerialChannel : IDisposable
    {
        private const int MaxLine = 400;
        private readonly StringBuilder waiting = new StringBuilder();
        private readonly byte[] block = new byte[256];

        /// <summary>Opens with DTR and RTS off. Throws UnauthorizedAccessException when in use, IOException when missing.</summary>
        public static SerialChannel Open(string port, int speed)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) return new WindowsSerial(port, speed);
            return new ManagedSerial(port, speed);
        }

        /// <summary>Waits a short time for data. Returns 0 when none came.</summary>
        protected abstract int Read(byte[] buffer);
        protected abstract void Write(byte[] data);
        protected abstract void ClearInput();
        public abstract void Dispose();

        public void Send(string text) { Write(Encoding.ASCII.GetBytes(text)); }

        public void Discard() { waiting.Clear(); ClearInput(); }

        /// <summary>The next line, or null when none is complete yet.</summary>
        public string ReadLine()
        {
            string line = TakeLine();
            if (line != null) return line;
            int n = Read(block);
            for (int i = 0; i < n; i++) waiting.Append(block[i] < 128 ? (char)block[i] : '?');
            line = TakeLine();
            if (line == null && waiting.Length > MaxLine) waiting.Clear();      // noise, not a reply
            return line;
        }

        private string TakeLine()
        {
            for (int i = 0; i < waiting.Length; i++)
            {
                if (waiting[i] != '\n') continue;
                string line = waiting.ToString(0, i).Trim();
                waiting.Remove(0, i + 1);
                return line;
            }
            return null;
        }
    }

    /// <summary>Direct use of the Windows serial functions. .NET's own SerialPort can crash a program when a USB adapter is unplugged.</summary>
    internal sealed class WindowsSerial : SerialChannel
    {
        private const uint ReadWrite = 0xC0000000, OpenExisting = 3, Forever = 0xFFFFFFFF, ClearAll = 0x000F, BinaryMode = 1;
        private const int AccessDenied = 5, SharingViolation = 32, ReadWaitMs = 200, WriteWaitMs = 2000, BufferBytes = 16384;
        private readonly SafeFileHandle handle;

        public WindowsSerial(string port, int speed)
        {
            handle = CreateFile(@"\\.\" + port, ReadWrite, 0, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int code = Marshal.GetLastWin32Error();
                if (code == AccessDenied || code == SharingViolation) throw new UnauthorizedAccessException(port + " is in use.");
                throw Failure("open", code);
            }
            try
            {
                var dcb = new Dcb { Length = Marshal.SizeOf(typeof(Dcb)) };
                Check(GetCommState(handle, ref dcb), "read the settings of");
                dcb.BaudRate = speed;
                dcb.Flags = BinaryMode;          // no parity, no handshake, DTR and RTS off
                dcb.ByteSize = 8;
                dcb.Parity = dcb.StopBits = 0;
                Check(SetCommState(handle, ref dcb), "set up");
                // a read returns at once when there is data and waits ReadWaitMs when there is none
                var wait = new Timeouts { ReadInterval = Forever, ReadPerByte = Forever, ReadTotal = ReadWaitMs, WritePerByte = 0, WriteTotal = WriteWaitMs };
                Check(SetCommTimeouts(handle, ref wait), "set up");
                SetupComm(handle, BufferBytes, BufferBytes);      // only a request, the driver may keep its own size
                ClearInput();
            }
            catch { handle.Dispose(); throw; }
        }

        private static IOException Failure(string what, int code) { return new IOException("Could not " + what + " the port (Windows error " + code + ")."); }
        private static void Check(bool ok, string what) { if (!ok) throw Failure(what, Marshal.GetLastWin32Error()); }

        protected override int Read(byte[] buffer)
        {
            int started = Environment.TickCount;
            uint n;
            Check(ReadFile(handle, buffer, (uint)buffer.Length, out n, IntPtr.Zero), "read");
            if (n == 0 && Environment.TickCount - started < 5) Thread.Sleep(10);   // some drivers do not wait after an unplug
            return (int)n;
        }

        protected override void Write(byte[] data)
        {
            uint n;
            Check(WriteFile(handle, data, (uint)data.Length, out n, IntPtr.Zero), "write to");
            if (n != data.Length) throw new IOException("The port did not take the data.");
        }

        protected override void ClearInput() { Check(PurgeComm(handle, ClearAll), "clear"); }

        public override void Dispose() { handle.Dispose(); }

        [StructLayout(LayoutKind.Sequential)]
        private struct Dcb
        {
            public int Length, BaudRate; public uint Flags; public ushort Reserved, XonLimit, XoffLimit;
            public byte ByteSize, Parity, StopBits, XonChar, XoffChar, ErrorChar, EofChar, EventChar; public ushort Reserved1;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Timeouts { public uint ReadInterval, ReadPerByte, ReadTotal, WritePerByte, WriteTotal; }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetCommState(SafeFileHandle h, ref Dcb dcb);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetCommState(SafeFileHandle h, ref Dcb dcb);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetCommTimeouts(SafeFileHandle h, ref Timeouts t);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetupComm(SafeFileHandle h, uint input, uint output);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool PurgeComm(SafeFileHandle h, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ReadFile(SafeFileHandle h, [Out] byte[] buffer, uint size, out uint read, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool WriteFile(SafeFileHandle h, byte[] buffer, uint size, out uint written, IntPtr overlapped);
    }

    /// <summary>Used only by the tests, which run on Linux.</summary>
    internal sealed class ManagedSerial : SerialChannel
    {
        private readonly SerialPort port;
        public ManagedSerial(string name, int speed)
        {
            port = new SerialPort(name, speed) { ReadTimeout = 200, WriteTimeout = 2000 };
            try { port.Open(); } catch { port.Dispose(); throw; }
        }
        protected override int Read(byte[] buffer) { try { return port.Read(buffer, 0, buffer.Length); } catch (TimeoutException) { return 0; } }
        protected override void Write(byte[] data) { port.Write(data, 0, data.Length); }
        protected override void ClearInput() { port.DiscardInBuffer(); }
        public override void Dispose() { port.Dispose(); }
    }
}
