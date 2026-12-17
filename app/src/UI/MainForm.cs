using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    public sealed class MainForm : Form
    {
        private readonly Session session = new Session();
        private readonly Panel host = new Panel { Dock = DockStyle.Fill };
        private readonly List<KeyValuePair<Button, Page>> pages = new List<KeyValuePair<Button, Page>>();
        private Page shown;

        public MainForm()
        {
            Text = AppInfo.Name + " " + AppInfo.Version;
            Font = Theme.Normal;
            BackColor = Theme.Back;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(Math.Min(Theme.Px(900), area.Width), Math.Min(Theme.Px(600), area.Height));
            Size = new Size(Math.Min(Theme.Px(1120), area.Width), Math.Min(Theme.Px(760), area.Height));
            Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (icon != null) Icon = icon;

            var nav = new Panel { Dock = DockStyle.Left, Width = Theme.Px(168), BackColor = Theme.Navy };
            var foot = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(26), BackColor = Color.White };
            foot.Controls.Add(new Label { Name = "footer", Text = AppInfo.Footer, Dock = DockStyle.Left, AutoSize = true, Padding = new Padding(Theme.Px(10), Theme.Px(4), 0, 0), Font = Theme.Small, ForeColor = Theme.Ink });
            Controls.Add(host);
            Controls.Add(nav);
            Controls.Add(foot);
            AddPage(nav, "Upgrade", new UpgradePage(session));
            AddPage(nav, "Measure", new MeasurePage(session));
            AddPage(nav, "Tools", new ToolsPage(session));
            AddPage(nav, "Beam pattern", new BeamPage(session));
            AddPage(nav, "Backups", new BackupPage(session));
            AddPage(nav, "Help", new HelpPage(session));
            var brand = new Label { Text = "VU3INI\nAntuino Upgrade", Dock = DockStyle.Top, Height = Theme.Px(78), ForeColor = Color.White, Font = Theme.Strong, TextAlign = ContentAlignment.MiddleCenter };
            nav.Controls.Add(brand);
            brand.SendToBack();
        }

        private void AddPage(Panel nav, string name, Page page)
        {
            var b = new Button { Text = "   " + name, Dock = DockStyle.Top, Height = Theme.Px(42), FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White, BackColor = Theme.Navy, Font = Theme.Normal };
            b.FlatAppearance.BorderSize = 0;
            b.Click += (s, e) => Open(page);
            nav.Controls.Add(b);
            b.BringToFront();
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            host.Controls.Add(page);
            pages.Add(new KeyValuePair<Button, Page>(b, page));
        }

        private void Open(Page page)
        {
            if (page == shown) return;
            if (shown != null && shown.Busy)
            {
                MessageBox.Show(this, "Please wait until the current step has finished, or stop it first.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (shown != null) { shown.Hidden(); shown.Visible = false; }
            shown = page;
            page.Visible = true;
            foreach (KeyValuePair<Button, Page> p in pages) p.Key.BackColor = p.Value == page ? Theme.Blue : Theme.Navy;
            page.Shown();
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Open(pages[0].Value); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (session.Writing)
            {
                e.Cancel = true;
                MessageBox.Show(this, "The Antuino is being written. Please wait until it has finished.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing) { if (disposing) session.Link.Dispose(); base.Dispose(disposing); }
    }
}
