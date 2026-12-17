using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Vu3ini.Antuino.Core
{
    public enum FirmwareKind { Unknown, OldV2, Upgraded }

    /// <summary>One saved copy of the Antuino's program and calibration memory.</summary>
    public sealed class Backup
    {
        private const string FlashName = "flash.hex", EepromName = "eeprom.hex", SumsName = "checksums.txt";

        public string Folder { get; private set; }
        public FirmwareKind Kind { get; private set; }
        public DateTime Created { get; private set; }
        public IntelHex Flash { get; private set; }
        public IntelHex Eeprom { get; private set; }
        /// <summary>False when the bootloader returned program bytes in place of the calibration memory.</summary>
        public bool EepromReadable { get; private set; }

        public string Title
        {
            get
            {
                string kind = Kind == FirmwareKind.OldV2 ? "Original firmware v2" : Kind == FirmwareKind.Upgraded ? "Upgraded firmware" : "Other firmware";
                return Created.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "   " + kind;
            }
        }

        /// <summary>Reads everything twice and keeps it only when both passes agree.</summary>
        public static async Task<Backup> CreateAsync(Programmer programmer, string port, int speed, IProgress<string> progress, CancellationToken stop)
        {
            string name = "backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string work = Path.Combine(AppInfo.BackupFolder, name + "_unfinished");
            Directory.CreateDirectory(work);
            try
            {
                for (int pass = 1; pass <= 2; pass++)
                {
                    progress.Report("Reading the program, pass " + pass + " of 2");
                    await programmer.ReadFlashAsync(port, speed, work, "flash" + pass + ".hex", stop);
                    progress.Report("Reading the calibration, pass " + pass + " of 2");
                    await programmer.ReadEepromAsync(port, speed, work, "eeprom" + pass + ".hex", stop);
                }
                progress.Report("Comparing both passes");
                KeepIfSame(work, "flash", Chip.FlashBytes, FlashName);
                KeepIfSame(work, "eeprom", Chip.EepromBytes, EepromName);
                WriteSums(work);
                string final = Path.Combine(AppInfo.BackupFolder, name);
                Directory.Move(work, final);
                return Load(final);
            }
            catch
            {
                DeleteFolder(work);
                throw;
            }
        }

        private static void KeepIfSame(string folder, string stem, int size, string final)
        {
            string a = Path.Combine(folder, stem + "1.hex"), b = Path.Combine(folder, stem + "2.hex");
            if (!IntelHex.Load(a, size).Data.SequenceEqual(IntelHex.Load(b, size).Data))
                throw new InvalidDataException("The two passes differ, so the backup was not kept. Check the USB cable and try again.");
            File.Move(a, Path.Combine(folder, final));
            File.Delete(b);
        }

        private static void DeleteFolder(string folder)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (IOException e) { Log.Write("Could not remove " + folder + ": " + e.Message); }
        }

        private static string Sum(string path)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        private static void WriteSums(string folder)
        {
            File.WriteAllLines(Path.Combine(folder, SumsName),
                new[] { FlashName, EepromName }.Select(n => Sum(Path.Combine(folder, n)) + "  " + n));
        }

        /// <summary>Opens a backup and checks it. Throws InvalidDataException when it is damaged.</summary>
        public static Backup Load(string folder)
        {
            string flash = Path.Combine(folder, FlashName), eeprom = Path.Combine(folder, EepromName), sums = Path.Combine(folder, SumsName);
            if (!File.Exists(flash) || !File.Exists(eeprom) || !File.Exists(sums)) throw new InvalidDataException("Files are missing from this backup.");
            foreach (string line in File.ReadAllLines(sums).Where(l => l.Length > 66))
            {
                string name = line.Substring(66);
                if (name != FlashName && name != EepromName) throw new InvalidDataException("The checksum list is damaged.");
                if (Sum(Path.Combine(folder, name)) != line.Substring(0, 64)) throw new InvalidDataException(name + " has changed since the backup was made.");
            }
            var b = new Backup
            {
                Folder = folder,
                Created = File.GetLastWriteTime(flash),
                Flash = IntelHex.Load(flash, Chip.FlashBytes),
                Eeprom = IntelHex.Load(eeprom, Chip.EepromBytes)
            };
            b.Kind = b.Flash.ContainsText(Chip.NewFirmwareMark) ? FirmwareKind.Upgraded
                : b.Flash.ContainsText(Chip.OldFirmwareMark) ? FirmwareKind.OldV2 : FirmwareKind.Unknown;
            b.EepromReadable = !b.Eeprom.Data.Take(256).SequenceEqual(b.Flash.Data.Take(256));
            return b;
        }

        public static List<Backup> LoadAll()
        {
            var all = new List<Backup>();
            if (!Directory.Exists(AppInfo.BackupFolder)) return all;
            foreach (string folder in Directory.GetDirectories(AppInfo.BackupFolder, "backup_*"))
                try { all.Add(Load(folder)); }
                catch (InvalidDataException e) { Log.Write("Skipped " + folder + ": " + e.Message); }
                catch (IOException e) { Log.Write("Skipped " + folder + ": " + e.Message); }
            return all.OrderByDescending(b => b.Created).ToList();
        }

        /// <summary>Copies in a backup made by the earlier "1 Read Antuino.bat" script.</summary>
        public static Backup Import(string source)
        {
            string flash = Path.Combine(source, "flash_1.hex"), eeprom = Path.Combine(source, "eeprom_1.hex");
            if (!File.Exists(flash) || !File.Exists(eeprom)) throw new InvalidDataException("That folder has no flash_1.hex and eeprom_1.hex.");
            IntelHex.Load(flash, Chip.FlashBytes);
            IntelHex.Load(eeprom, Chip.EepromBytes);
            DateTime made = File.GetLastWriteTime(flash);
            string folder = Path.Combine(AppInfo.BackupFolder, "backup_" + made.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_imported");
            if (Directory.Exists(folder)) throw new InvalidDataException("That backup is already in the list.");
            Directory.CreateDirectory(folder);
            File.Copy(flash, Path.Combine(folder, FlashName));
            File.Copy(eeprom, Path.Combine(folder, EepromName));
            WriteSums(folder);
            return Load(folder);
        }

        /// <summary>Puts program and calibration back. The bootloader area is left out.</summary>
        public async Task RestoreAsync(Programmer programmer, string port, int speed, IProgress<string> progress)
        {
            if (Kind == FirmwareKind.Unknown) throw new InvalidDataException("This backup is not from an Antuino.");
            string work = Path.Combine(Path.GetTempPath(), "VU3INI_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                // the full area, so nothing of a longer program stays behind
                Flash.First(Chip.ProgramBytes).Save(Path.Combine(work, "restore.hex"), Chip.ProgramBytes);
                Eeprom.Save(Path.Combine(work, "eeprom.hex"), Chip.EepromBytes);
                progress.Report("Writing and checking the program");
                await programmer.WriteFlashAsync(port, speed, work, "restore.hex");
                if (!EepromReadable) return;
                progress.Report("Writing and checking the calibration");
                await programmer.WriteEepromAsync(port, speed, work, "eeprom.hex");
            }
            finally { DeleteFolder(work); }
        }
    }
}
