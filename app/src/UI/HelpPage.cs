using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    public sealed class HelpPage : Page
    {
        private const string Text1 =
            "USING THE UPGRADED ANTUINO\n\n" +
            "Turn the knob to move between the fields, press to select. On a number, turn to change it and press again to keep it. Spin the knob faster for bigger steps.\n\n" +
            "BAND opens the ham band buttons: 160, 80, 60, 40, 30, 20, 17, 15, 12, 10, 6, 2 m and 70 cm. Turn to a band and press. The Antuino jumps to it, sets a fitting span and puts you on PLOT, so one more press draws the curve.\n\n" +
            "PLOT marks the best point by itself. Turn the knob to read other points, press to leave. Press during a sweep to stop it.\n\n" +
            "CAL at the right means the factory calibration is still in use. QRM means an outside signal is disturbing the SWR reading.\n\n" +
            "To calibrate without a PC, hold the knob down while switching on.\n\n" +
            "GOOD TO KNOW\n\n" +
            "Never connect a transmitter to RF IN or RF OUT.\n\n" +
            "Readings within a few kHz of 24.993 MHz are unreliable. That is the Antuino's own intermediate frequency.\n\n" +
            "The Antuino measures how much is reflected, not the phase. It cannot show R, X or a Smith chart.\n\n" +
            "70 cm works on the third harmonic and is less sensitive, as before.\n\n" +
            "IF SOMETHING GOES WRONG\n\n" +
            "If the screen stays blank after an interrupted install, the Antuino is not dead. Its bootloader is never touched. Run step 1 and step 3 again, or restore your backup.\n\n";

        public HelpPage(Session session) : base(session, "Help", AppInfo.Name + " " + AppInfo.Version + ", firmware " + AppInfo.FirmwareVersion)
        {
            string about = "ABOUT\n\n" + AppInfo.Name + " by Sasanka Boruah, VU3INI, " + AppInfo.Email + ".\n\n" +
                "The firmware is based on Antuino v2.1 by Ashhar Farhan, VU2ESE, and is free software under the GNU GPL v3. Its source code is in the \"source\" folder next to this program. " +
                "It uses the Arduino GLCD library (LGPL) and is written to the chip by AVRDUDE (GPL v2). The full licences are in the \"licences\" folder.\n\n" +
                "Backups, sweeps, reports and the log are in:\n" + AppInfo.DataFolder;
            var box = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = System.Drawing.Color.White, Font = Theme.Normal, Dock = DockStyle.Fill, Text = (Text1 + about).Replace("\n", "\r\n"), BorderStyle = BorderStyle.FixedSingle };
            box.Select(0, 0);
            Body.Controls.Add(box);
        }
    }
}
