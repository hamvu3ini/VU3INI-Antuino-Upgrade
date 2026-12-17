using System;
using System.Threading;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            bool first;
            using (new Mutex(true, "VU3INI_Antuino_Upgrade", out first))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (!first)
                {
                    MessageBox.Show(AppInfo.Name + " is already open.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Report(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Fatal: " + e.ExceptionObject);
                Log.Write("Started " + AppInfo.Version + " on " + Environment.OSVersion);
                Application.Run(new MainForm());
            }
        }

        private static void Report(Exception e)
        {
            Log.Write("Unexpected: " + e);
            MessageBox.Show("Something unexpected went wrong:\n\n" + e.Message + "\n\nThe details are in " + AppInfo.LogPath, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
