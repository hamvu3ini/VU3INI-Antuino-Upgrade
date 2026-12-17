using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Vu3ini.Antuino.Core
{
    /// <summary>Reads, checks and writes Intel HEX files.</summary>
    public sealed class IntelHex
    {
        private const byte Blank = 0xFF;
        private const long MaxFileBytes = 1024 * 1024;

        public byte[] Data { get; private set; }

        public IntelHex(byte[] data) { Data = data; }

        /// <summary>Loads a file into a blank image of the given size. Throws InvalidDataException when damaged.</summary>
        public static IntelHex Load(string path, int size)
        {
            if (new FileInfo(path).Length > MaxFileBytes) throw new InvalidDataException("The file is too large.");
            var data = new byte[size];
            for (int i = 0; i < size; i++) data[i] = Blank;
            int high = 0, number = 0;
            bool ended = false;
            foreach (string raw in File.ReadLines(path))
            {
                number++;
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (ended) throw Damaged(number, "data after the end mark");
                byte[] r = ParseLine(line, number);
                int address = r[1] << 8 | r[2];
                switch (r[3])
                {
                    case 0:
                        if (high + address + r[0] > size) throw Damaged(number, "address outside the memory");
                        Array.Copy(r, 4, data, high + address, r[0]);
                        break;
                    case 1: ended = true; break;
                    case 2: high = (r[4] << 8 | r[5]) * 16; break;
                    case 4: high = (r[4] << 8 | r[5]) << 16; break;
                    case 3: case 5: break;
                    default: throw Damaged(number, "unknown record");
                }
            }
            if (!ended) throw new InvalidDataException("The file is cut short, its end mark is missing.");
            return new IntelHex(data);
        }

        private static byte[] ParseLine(string line, int number)
        {
            if (line[0] != ':' || line.Length < 11 || line.Length % 2 == 0) throw Damaged(number, "bad length");
            var r = new byte[(line.Length - 1) / 2];
            int sum = 0;
            for (int i = 0; i < r.Length; i++)
            {
                if (!byte.TryParse(line.Substring(1 + i * 2, 2), NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out r[i])) throw Damaged(number, "not hexadecimal");
                sum += r[i];
            }
            if (r.Length != r[0] + 5) throw Damaged(number, "bad length");
            if ((sum & 0xFF) != 0) throw Damaged(number, "checksum is wrong");
            if ((r[3] == 2 || r[3] == 4) && r[0] != 2) throw Damaged(number, "bad length");
            return r;
        }

        private static InvalidDataException Damaged(int line, string why)
        {
            return new InvalidDataException("The file is damaged at line " + line + ": " + why + ".");
        }

        /// <summary>Bytes in use, counted from the start to the last one that is not blank.</summary>
        public int UsedLength
        {
            get
            {
                int n = Data.Length;
                while (n > 0 && Data[n - 1] == Blank) n--;
                return n;
            }
        }

        /// <summary>A copy cut to the first bytes, used to leave the bootloader out of a restore.</summary>
        public IntelHex First(int bytes)
        {
            var part = new byte[bytes];
            Array.Copy(Data, part, Math.Min(bytes, Data.Length));
            return new IntelHex(part);
        }

        public bool ContainsText(string text)
        {
            byte[] find = Encoding.ASCII.GetBytes(text);
            for (int i = 0; i + find.Length <= Data.Length; i++)
            {
                int j = 0;
                while (j < find.Length && Data[i + j] == find[j]) j++;
                if (j == find.Length) return true;
            }
            return false;
        }

        public void Save(string path, int length)
        {
            var lines = new List<string>();
            for (int a = 0; a < length; a += 16)
            {
                int n = Math.Min(16, length - a);
                int sum = n + (a >> 8) + (a & 0xFF);
                var b = new StringBuilder(string.Format(CultureInfo.InvariantCulture, ":{0:X2}{1:X4}00", n, a));
                for (int i = 0; i < n; i++)
                {
                    b.Append(Data[a + i].ToString("X2", CultureInfo.InvariantCulture));
                    sum += Data[a + i];
                }
                b.Append(((-sum) & 0xFF).ToString("X2", CultureInfo.InvariantCulture));
                lines.Add(b.ToString());
            }
            lines.Add(":00000001FF");
            File.WriteAllLines(path, lines);
        }
    }
}
