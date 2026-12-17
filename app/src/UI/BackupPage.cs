using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    /// <summary>Lists backups and puts one back.</summary>
    public sealed class BackupPage : Page
    {
        private readonly ListBox list = new ListBox { Font = Theme.Normal, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle };
        private readonly Button restore, import;
        private List<Backup> backups = new List<Backup>();

        public BackupPage(Session session) : base(session, "Backups", "Put the Antuino back exactly as it was. Damaged backups are left out of this list.")
        {
            restore = Theme.Button("Put the chosen backup back", async (s, e) => await Guard(Restore), true);
            import = Theme.Button("Add my earlier backup folder", (s, e) => Import());
            Theme.Stack(Body, Theme.Label("Connect the Antuino and do step 1 on the Upgrade page before restoring."), Theme.Row(restore, import, Theme.Button("Open the backup folder", (s, e) => OpenFolder())), list);
        }

        public override void Shown()
        {
            backups = Backup.LoadAll();
            list.Items.Clear();
            foreach (Backup b in backups) list.Items.Add(b.Title);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }

        protected override void BusyChanged() { restore.Enabled = import.Enabled = list.Enabled = !Busy; }

        private async Task Restore()
        {
            if (list.SelectedIndex < 0) throw new InvalidOperationException("Choose a backup first.");
            if (Session.BootSpeed == 0) throw new InvalidOperationException("Please do step 1 on the Upgrade page first, so the right port is used.");
            Backup b = backups[list.SelectedIndex];
            if (MessageBox.Show(this, "This replaces the firmware and calibration now on the Antuino with:\n\n" + b.Title + "\n\nContinue?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            await Session.Link.CloseAsync();
            Session.RaiseLinkChanged();
            Session.Writing = true;
            try { await b.RestoreAsync(Session.Programmer, Session.Port, Session.BootSpeed, new Progress<string>(t => { if (Session.Writing) Say(t + ". Do not unplug..."); })); }
            finally { Session.Writing = false; }
            Say("Restored and verified: " + b.Title);
        }

        private void Import()
        {
            using (var d = new FolderBrowserDialog { Description = "Choose the folder with flash_1.hex and eeprom_1.hex, for example backup_20261217_070137" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { Backup b = Backup.Import(d.SelectedPath); Shown(); Say("Added: " + b.Title); }
                catch (InvalidDataException e) { Say(e.Message, true); }
                catch (IOException e) { Say(e.Message, true); }
                catch (UnauthorizedAccessException e) { Say(e.Message, true); }
            }
        }

        private void OpenFolder()
        {
            try { Directory.CreateDirectory(AppInfo.BackupFolder); using (Process.Start(new ProcessStartInfo(AppInfo.BackupFolder) { UseShellExecute = true })) { } }
            catch (IOException e) { Say(e.Message, true); }
            catch (System.ComponentModel.Win32Exception e) { Say(e.Message, true); }
        }
    }
}
