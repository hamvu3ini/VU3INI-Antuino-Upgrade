using System;
using System.IO;

namespace Vu3ini.Antuino.Core
{
    /// <summary>Plain text log, restarted when it passes 1 MB.</summary>
    public static class Log
    {
        private const long MaxBytes = 1024 * 1024;
        private static readonly object Gate = new object();

        public static void Write(string text)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(AppInfo.DataFolder);
                    var info = new FileInfo(AppInfo.LogPath);
                    if (info.Exists && info.Length > MaxBytes) info.Delete();
                    File.AppendAllText(AppInfo.LogPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + text + Environment.NewLine);
                }
                catch (IOException) { /* a full or locked disk must not stop the upgrade itself */ }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
