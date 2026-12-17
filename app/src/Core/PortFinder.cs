using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Vu3ini.Antuino.Core
{
    public sealed class PortInfo
    {
        public string Port;
        public string Description;
        /// <summary>True for the CH340 USB chip used in the Antuino.</summary>
        public bool LooksLikeAntuino;
        public override string ToString() { return Port + "   " + Description; }
    }

    /// <summary>Lists serial ports and names them from the USB section of the registry. No port is opened.</summary>
    public static class PortFinder
    {
        private const string UsbKey = @"SYSTEM\CurrentControlSet\Enum\USB";
        private const string Ch340 = "VID_1A86";
        private static readonly Regex Valid = new Regex(@"^(COM[0-9]{1,3}|/dev/[A-Za-z0-9_/]{1,60})\z");

        public static bool IsValidName(string port) { return port != null && Valid.IsMatch(port); }

        public static List<PortInfo> List()
        {
            Dictionary<string, PortInfo> usb = ReadUsb();
            var found = new List<PortInfo>();
            foreach (string name in SerialPort.GetPortNames().Distinct().Where(IsValidName))
            {
                PortInfo info;
                if (!usb.TryGetValue(name, out info)) info = new PortInfo { Port = name, Description = "Serial port" };
                found.Add(info);
            }
            return found.OrderByDescending(p => p.LooksLikeAntuino).ThenBy(p => p.Port.Length).ThenBy(p => p.Port).ToList();
        }

        private static Dictionary<string, PortInfo> ReadUsb()
        {
            var result = new Dictionary<string, PortInfo>(StringComparer.OrdinalIgnoreCase);
            using (RegistryKey root = Registry.LocalMachine.OpenSubKey(UsbKey))
            {
                if (root == null) return result;
                foreach (string device in root.GetSubKeyNames().Where(n => n.StartsWith("VID_", StringComparison.OrdinalIgnoreCase)))
                    ReadDevice(root, device, result);
            }
            return result;
        }

        private static void ReadDevice(RegistryKey root, string device, Dictionary<string, PortInfo> result)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(device))
                    foreach (string instance in key.GetSubKeyNames())
                        using (RegistryKey one = key.OpenSubKey(instance))
                        using (RegistryKey settings = key.OpenSubKey(instance + @"\Device Parameters"))
                        {
                            string port = settings == null ? null : settings.GetValue("PortName") as string;
                            if (!IsValidName(port)) continue;
                            string name = one.GetValue("FriendlyName") as string ?? "USB serial port";
                            result[port] = new PortInfo
                            {
                                Port = port,
                                Description = name.Replace("(" + port + ")", "").Trim(),
                                LooksLikeAntuino = device.StartsWith(Ch340, StringComparison.OrdinalIgnoreCase)
                            };
                        }
            }
            catch (System.Security.SecurityException) { /* some device keys are closed to normal users */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
