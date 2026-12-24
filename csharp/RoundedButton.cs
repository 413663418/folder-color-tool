using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FolderHeat
{
    internal enum ButtonMark { None, Add, Down, Up }

    // Retain native Button keyboard, accessibility and dialog behaviour.
    internal class RoundedButton : Button
    {
        internal static readonly Color Accent = Color.FromArgb(50, 102, 220);
        internal ButtonMark Mark;
        internal bool Secondary;
        bool over, pressed;

        public RoundedButton()
        {
            DoubleBuffered = true;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            BackColor = Color.White;
            ForeColor = Color.FromArgb(39, 55, 78);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            pressed = e.Button == MouseButtons.Left;
            Invalidate();
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { pressed = false; Invalidate(); }
        }

        internal static GraphicsPath Outline(Rectangle bounds, float scale)
        {
            float width = Math.Max(1, scale);
            float d = Math.Min(14 * scale, Math.Min(bounds.Width, bounds.Height) - width);
            float l = bounds.Left + width / 2, top = bounds.Top + width / 2;
            float r = bounds.Right - width / 2 - d, b = bounds.Bottom - width / 2 - d;
            var path = new GraphicsPath();
            path.AddArc(l, top, d, d, 180, 90);
            path.AddArc(r, top, d, d, 270, 90);
            path.AddArc(r, b, d, d, 0, 90);
            path.AddArc(l, b, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? SystemColors.Control);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            float width = Math.Max(1, scale);
            if (Width <= width || Height <= width) return;
            bool white = BackColor.ToArgb() == Color.White.ToArgb();
            bool focus = Focused && ShowFocusCues;
            Color ink = !Enabled ? SystemColors.GrayText : Secondary ? Color.FromArgb(28, 65, 132) : ForeColor;
            var fill = !Enabled ? Color.FromArgb(240, 243, 248) :
                Secondary ? (pressed ? Color.FromArgb(190, 213, 255) :
                    over ? Color.FromArgb(208, 226, 255) : Color.FromArgb(226, 237, 255)) :
                !over ? BackColor :
                white ? (pressed ? Color.FromArgb(223, 233, 253) : Color.FromArgb(241, 246, 255))
                : ControlPaint.Dark(BackColor, pressed ? .22f : .06f);
            using (var path = Outline(ClientRectangle, scale))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (Secondary || white || focus)
                    using (var pen = new Pen(focus || over ? Accent : Secondary ? Color.FromArgb(144, 175, 226) : FlatAppearance.BorderColor, width))
                        g.DrawPath(pen, path);
                if (focus)
                {
                    using (var pen = new Pen(ink, width) { DashStyle = DashStyle.Dot })
                    using (var m = new Matrix())
                    {
                        m.Translate(4 * scale, 4 * scale);
                        m.Scale(1 - 8 * scale / Width, 1 - 8 * scale / Height);
                        path.Transform(m);
                        g.DrawPath(pen, path);
                    }
                }
            }
            var bounds = ClientRectangle;
            float y = Height / 2f;
            using (var pen = new Pen(ink, 1.55f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                int inset = (int)Math.Round(18 * scale);
                if (Mark == ButtonMark.Add)
                {
                    float x = 21 * scale;
                    g.DrawLine(pen, x - 5 * scale, y, x + 5 * scale, y);
                    g.DrawLine(pen, x, y - 5 * scale, x, y + 5 * scale);
                    bounds.X += inset;
                    bounds.Width -= inset;
                }
                else if (Mark != ButtonMark.None)
                {
                    float x = Width - inset, dy = Mark == ButtonMark.Down ? 2 * scale : -2 * scale;
                    g.DrawLines(pen, new[] { new PointF(x - 4 * scale, y - dy), new PointF(x, y + dy),
                        new PointF(x + 4 * scale, y - dy) });
                    bounds.Width -= inset;
                }
            }
            TextRenderer.DrawText(g, Text, Font, bounds, ink, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class FilterButton : RoundedButton
    {
        readonly AppMenu choices = new AppMenu(160);
        int selected = -1;
        public event EventHandler SelectedIndexChanged;
        public bool DroppedDown => choices.Visible;
        public int SelectedIndex
        {
            get => selected;
            set
            {
                if (value == selected) return;
                if (value < 0 || value >= choices.Items.Count) throw new ArgumentOutOfRangeException(nameof(value));
                selected = value;
                Text = choices.Items[value].Text;
                AccessibleName = "筛选图标：" + Text;
                foreach (ToolStripMenuItem item in choices.Items) item.Checked = item == choices.Items[value];
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public FilterButton()
        {
            Mark = ButtonMark.Down;
            var glyphs = new[] { "\uE8B7", "\uE790", "\uE91B", "\uECCA" };
            foreach (string label in new[] { "全部文件夹", "已配色", "自定义图片", "未设置" })
            {
                int index = choices.Items.Count;
                choices.Entry(label, glyphs[index], () => SelectedIndex = index);
            }
            SelectedIndex = 0;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            choices.MinimumSize = new Size(Width, 0);
            choices.Show(this, 0, Height);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F4 || keyData == (Keys.Alt | Keys.Down)) { PerformClick(); return true; }
            if (keyData == Keys.Down || keyData == Keys.Up)
            {
                SelectedIndex = Math.Max(0, Math.Min(choices.Items.Count - 1, selected + (keyData == Keys.Down ? 1 : -1)));
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) choices.Dispose();
            base.Dispose(disposing);
        }
    }
}
