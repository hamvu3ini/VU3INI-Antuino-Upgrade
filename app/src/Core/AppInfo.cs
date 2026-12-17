using System;
using System.IO;

namespace Vu3ini.Antuino.Core
{
    /// <summary>Names, versions and folders in one place.</summary>
    public static class AppInfo
    {
        public const string Name = "VU3INI Antuino Upgrade";
        public const string Version = BuildVersion.App;
        public const string FirmwareVersion = "3.0.0";   // keep equal to FW_VERSION in config.h
        public const string Footer = "By Sasanka Boruah -VU3INI";
        public const string Email = "hamvu3ini@gmail.com";
        public const string FirmwareFile = "VU3INI_Antuino.hex";

        public static string ProgramFolder { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string FirmwarePath { get { return Path.Combine(ProgramFolder, "firmware", FirmwareFile); } }
        public static string DriverFolder { get { return Path.Combine(ProgramFolder, "driver"); } }

        /// <summary>Documents\VU3INI Antuino Upgrade. Holds backups, sweeps and reports.</summary>
        public static string DataFolder
        {
            get
            {
                string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return Path.Combine(documents, Name);
            }
        }
        public static string BackupFolder { get { return Path.Combine(DataFolder, "Backups"); } }
        public static string MeasureFolder { get { return Path.Combine(DataFolder, "Measurements"); } }
        public static string LogPath { get { return Path.Combine(DataFolder, "log.txt"); } }
    }
}
