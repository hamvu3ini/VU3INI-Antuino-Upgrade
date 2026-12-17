namespace Vu3ini.Antuino.Core
{
    /// <summary>Memory layout of the Arduino Nano in the Antuino.</summary>
    public static class Chip
    {
        public const string Part = "atmega328p";
        public const int FlashBytes = 32768;
        public const int EepromBytes = 1024;
        /// <summary>The bootloader starts here at the earliest. Nothing is ever written at or above it.</summary>
        public const int ProgramBytes = 0x7800;
        public const string OldFirmwareMark = "*Antuino v2";
        public const string NewFirmwareMark = "VU3INI-ANTUINO";
    }
}
