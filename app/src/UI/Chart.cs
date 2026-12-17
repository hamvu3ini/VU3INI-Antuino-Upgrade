using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Vu3ini.Antuino.Core;

namespace Vu3ini.Antuino.UI
{
    /// <summary>Line chart for sweeps. Shows SWR for SWR sweeps and dB for the others.</summary>
    public sealed class Chart : Control
    {
        private sealed class Trace { public Sweep Sweep; public Color Color; public double[] Y; }
        private readonly List<Trace> traces = new List<Trace>();
        private double x1, x2, y1, y2, yStep;
        private bool swr;
        private int mouseX = -1;

        public Chart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Font = Theme.Small;
        }

        public void Show(IEnumerable<Sweep> sweeps)
        {
            traces.Clear();
            int n = 0;
            List<Sweep> list = sweeps.ToList();
            foreach (Sweep s in list)
            {
                Color color = Theme.Traces[n++ % Theme.Traces.Length];
                if (s.Mode != list[0].Mode) continue;      // SWR and dB do not share an axis
                traces.Add(new Trace { Sweep = s, Color = color, Y = s.Mode == MeasureMode.Swr ? s.Values.Select(Rf.SwrFromLoss).ToArray() : s.Values });
            }
            if (traces.Count > 0) FitAxes();
            Invalidate();
        }

        private void FitAxes()
        {
            swr = traces[0].Sweep.Mode == MeasureMode.Swr;
            x1 = traces.Min(t => t.Sweep.MHz(0));
            x2 = traces.Max(t => t.Sweep.MHz(t.Sweep.Count - 1));
            double lo = traces.Min(t => t.Y.Min()), hi = traces.Max(t => t.Y.Max());
            if (swr)
            {
                y1 = 1;
                y2 = lo > 5 ? 20 : hi <= 2.9 ? 3 : hi <= 5 || lo < 2.5 ? 5 : 10;
                yStep = y2 == 3 ? 0.25 : y2 == 5 ? 0.5 : y2 == 10 ? 1 : 2;
                return;
            }
            double range = Math.Max(hi - lo, 2);
            yStep = new[] { 0.5, 1, 2, 5, 10, 20 }.First(s => range / s <= 10 || s == 20);
            y1 = Math.Floor(lo / yStep) * yStep;
            y2 = Math.Ceiling(hi / yStep) * yStep;
            if (y2 <= y1) y2 = y1 + yStep;
        }

        private Rectangle Plot { get { return Rectangle.FromLTRB(Theme.Px(52), Theme.Px(26), Width - Theme.Px(16), Height - Theme.Px(30)); } }
        private float X(double mhz) { Rectangle p = Plot; return (float)(p.Left + (mhz - x1) / (x2 - x1) * p.Width); }
        private float Y(double v) { Rectangle p = Plot; return (float)(p.Bottom - (Math.Max(y1, Math.Min(y2, v)) - y1) / (y2 - y1) * p.Height); }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); mouseX = e.X; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouseX = -1; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            using (var border = new Pen(Theme.Line)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            Rectangle p = Plot;
            if (p.Width < 20 || p.Height < 20) return;
            if (traces.Count == 0)
            {
                TextRenderer.DrawText(g, "No sweep yet", Theme.Normal, ClientRectangle, Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            DrawGrid(g, p);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (Trace t in Enumerable.Reverse(traces))
            {
                PointF[] line = Enumerable.Range(0, t.Y.Length).Select(i => new PointF(X(t.Sweep.MHz(i)), Y(t.Y[i]))).ToArray();
                using (var pen = new Pen(t.Color, Theme.Px(2)) { LineJoin = LineJoin.Round }) if (line.Length > 1) g.DrawLines(pen, line);
            }
            g.SmoothingMode = SmoothingMode.Default;
            if (mouseX >= p.Left && mouseX <= p.Right) DrawReadout(g, p);
        }

        private void DrawGrid(Graphics g, Rectangle p)
        {
            using (var grid = new Pen(Color.FromArgb(230, 234, 240)))
            using (var limit = new Pen(Theme.Good) { DashStyle = DashStyle.Dash })
            {
                for (double v = y1; v <= y2 + yStep / 100; v += yStep)
                {
                    int y = (int)Y(v);
                    g.DrawLine(swr && Math.Abs(v - 2) < 1e-9 ? limit : grid, p.Left, y, p.Right, y);
                    TextRenderer.DrawText(g, v.ToString(swr && yStep < 1 ? "0.0#" : "0.#"), Font, new Rectangle(0, y - Theme.Px(9), p.Left - Theme.Px(5), Theme.Px(18)), Theme.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
                int columns = Math.Max(2, Math.Min(10, p.Width / Theme.Px(86)));
                string format = x2 - x1 < 0.001 ? "0.000000" : x2 - x1 < 0.02 ? "0.00000" : "0.000";
                for (int i = 0; i <= columns; i++)
                {
                    int x = p.Left + p.Width * i / columns;
                    g.DrawLine(grid, x, p.Top, x, p.Bottom);
                    TextRenderer.DrawText(g, (x1 + (x2 - x1) * i / columns).ToString(format), Font, new Rectangle(i == 0 ? x - Theme.Px(4) : Math.Min(x - Theme.Px(45), Width - Theme.Px(92)), p.Bottom + Theme.Px(4), Theme.Px(90), Theme.Px(18)), Theme.Dim, i == 0 ? TextFormatFlags.Left : i == columns ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter);
                }
            }
            TextRenderer.DrawText(g, swr ? "SWR" : "dB", Theme.Small, new Point(Theme.Px(8), Theme.Px(5)), Theme.Ink);
            TextRenderer.DrawText(g, "MHz", Theme.Small, new Point(Theme.Px(8), Height - Theme.Px(26)), Theme.Ink, Color.White);
        }

        private void DrawReadout(Graphics g, Rectangle p)
        {
            double mhz = x1 + (x2 - x1) * (mouseX - p.Left) / p.Width;
            using (var pen = new Pen(Theme.Dim)) g.DrawLine(pen, mouseX, p.Top, mouseX, p.Bottom);
            string text = mhz.ToString(x2 - x1 < 0.02 ? "0.000000" : "0.000") + " MHz";
            foreach (Trace t in traces)
            {
                int i = (int)Math.Round((mhz * 1e6 - t.Sweep.FirstHz) / t.Sweep.StepHz);
                if (i >= 0 && i < t.Y.Length) text += "     " + (t.Sweep.Name.Length > 0 ? t.Sweep.Name + "  " : "") + t.Y[i].ToString("0.00");
            }
            TextRenderer.DrawText(g, text, Theme.Small, new Rectangle(p.Left, Theme.Px(5), p.Width, Theme.Px(18)), Theme.Ink, TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Polar chart of signal level against beam heading.</summary>
    public sealed class PolarChart : Control
    {
        private const double RangeDb = 40;
        private List<BeamPoint> points = new List<BeamPoint>();

        public PolarChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void Show(IEnumerable<BeamPoint> p) { points = p.OrderBy(q => q.Heading).ToList(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float r = Math.Min(Width, Height) / 2f - Theme.Px(30), cx = Width / 2f, cy = Height / 2f;
            if (r < 30) return;
            using (var grid = new Pen(Theme.Line))
            {
                for (int db = 0; db < RangeDb; db += 10)
                {
                    float q = (float)(r * (1 - db / RangeDb));
                    g.DrawEllipse(grid, cx - q, cy - q, 2 * q, 2 * q);
                    TextRenderer.DrawText(g, db == 0 ? "0 dB" : "-" + db, Theme.Small, new Point((int)cx + 3, (int)(cy - q) + 1), Theme.Dim);
                }
                for (int a = 0; a < 360; a += 30)
                {
                    PointF end = At(cx, cy, r, a), label = At(cx, cy, r + Theme.Px(15), a);
                    g.DrawLine(grid, cx, cy, end.X, end.Y);
                    var box = new Rectangle((int)label.X - Theme.Px(20), (int)label.Y - Theme.Px(9), Theme.Px(40), Theme.Px(18));
                    TextRenderer.DrawText(g, a.ToString(), Theme.Small, box, Theme.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
            if (points.Count == 0) return;
            double peak = points.Max(p => p.Dbm);
            PointF[] line = points.Select(p => At(cx, cy, (float)(r * Math.Max(0, 1 - (peak - p.Dbm) / RangeDb)), p.Heading)).ToArray();
            using (var pen = new Pen(Theme.Blue, Theme.Px(2))) using (var fill = new SolidBrush(Color.FromArgb(50, Theme.Blue))) using (var dot = new SolidBrush(Theme.Blue))
            {
                if (line.Length > 2) { g.FillPolygon(fill, line); g.DrawPolygon(pen, line); }
                foreach (PointF p in line) g.FillEllipse(dot, p.X - Theme.Px(3), p.Y - Theme.Px(3), Theme.Px(6), Theme.Px(6));
            }
        }

        private static PointF At(float cx, float cy, float r, double degrees)
        {
            double a = degrees * Math.PI / 180;
            return new PointF((float)(cx + r * Math.Sin(a)), (float)(cy - r * Math.Cos(a)));
        }
    }
}
