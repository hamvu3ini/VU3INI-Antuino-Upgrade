using System;
using System.Drawing;
using System.Windows.Forms;

namespace Vu3ini.Antuino.UI
{
    /// <summary>VU3INI blue, white and grey, plus small factories so every page looks the same.</summary>
    public static class Theme
    {
        public static readonly Color Navy = Color.FromArgb(16, 42, 82), Blue = Color.FromArgb(28, 92, 178), Pale = Color.FromArgb(228, 237, 249),
            Back = Color.FromArgb(245, 247, 250), Line = Color.FromArgb(206, 213, 223), Ink = Color.FromArgb(30, 38, 50), Dim = Color.FromArgb(92, 102, 117),
            Good = Color.FromArgb(22, 121, 66), Bad = Color.FromArgb(183, 34, 34), Warn = Color.FromArgb(150, 90, 0);
        public static readonly Color[] Traces = { Blue, Color.FromArgb(200, 80, 20), Color.FromArgb(22, 121, 66), Color.FromArgb(120, 60, 160), Color.FromArgb(90, 100, 115) };

        private static readonly float Scale = ReadScale();
        private static float ReadScale() { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiX / 96f); }
        /// <summary>Pixels at 100 % display scaling, converted to this screen.</summary>
        public static int Px(int v) { return (int)Math.Round(v * Scale); }

        public static Font Normal = new Font("Segoe UI", 9.75f), Strong = new Font("Segoe UI", 9.75f, FontStyle.Bold),
            Title = new Font("Segoe UI", 16f, FontStyle.Bold), Huge = new Font("Segoe UI", 26f, FontStyle.Bold), Small = new Font("Segoe UI", 8.5f);

        public static Button Button(string text, EventHandler click, bool main = false)
        {
            var b = new Button
            {
                Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlatStyle = FlatStyle.Flat, Font = main ? Strong : Normal,
                Padding = new Padding(Px(8), Px(3), Px(8), Px(3)), Margin = new Padding(0, Px(3), Px(8), Px(3)), UseVisualStyleBackColor = false
            };
            Paint(b, main);
            b.EnabledChanged += (s, e) => Paint(b, main);
            b.Click += click;
            return b;
        }

        private static void Paint(Button b, bool main)
        {
            b.BackColor = !b.Enabled ? Color.FromArgb(225, 229, 235) : main ? Blue : Color.White;
            b.ForeColor = !b.Enabled ? Dim : main ? Color.White : Ink;
            b.FlatAppearance.BorderColor = main && b.Enabled ? Blue : Line;
        }

        public static Label Label(string text, Font font = null, Color? color = null)
        {
            return new Label { Text = text, AutoSize = true, Font = font ?? Normal, ForeColor = color ?? Ink, Margin = new Padding(0, Px(6), Px(8), Px(3)) };
        }

        public static NumericUpDown Number(decimal value, decimal min, decimal max, int decimals, decimal step, int width = 92)
        {
            return new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = decimals, Increment = step, Value = value, Width = Px(width), Font = Normal, Margin = new Padding(0, Px(4), Px(10), Px(3)) };
        }

        public static ComboBox Choice(int width, params object[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(width), Font = Normal, Margin = new Padding(0, Px(4), Px(10), Px(3)) };
            c.Items.AddRange(items);
            if (items.Length > 0) c.SelectedIndex = 0;
            return c;
        }

        public static FlowLayoutPanel Row(params Control[] controls)
        {
            var p = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Dock = DockStyle.Top, Margin = Padding.Empty };
            p.Controls.AddRange(controls);
            return p;
        }

        /// <summary>Stacks controls from top to bottom. The last one fills the rest.</summary>
        public static void Stack(Control parent, params Control[] controls)
        {
            parent.SuspendLayout();
            for (int i = controls.Length - 1; i >= 0; i--)
            {
                controls[i].Dock = i == controls.Length - 1 ? DockStyle.Fill : DockStyle.Top;
                parent.Controls.Add(controls[i]);
            }
            parent.ResumeLayout();
        }
    }
}
