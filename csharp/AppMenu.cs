using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FolderHeat
{
    // Keep ToolStrip's keyboard navigation, focus handling and screen-edge placement.
    internal sealed class AppMenu : ContextMenuStrip
    {
        readonly int logicalWidth;
        public AppMenu(int width = 206)
        {
            logicalWidth = width;
            ShowImageMargin = ShowCheckMargin = false;
            DropShadowEnabled = true;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(39, 55, 78);
            Font = new Font("Microsoft YaHei UI", 9.5f);
            Renderer = new MenuPaint();
            Padding = new Padding(1, 6, 1, 6);
        }

        public ToolStripMenuItem Entry(string text, string glyph, Action action, bool danger = false)
        {
            var item = new ToolStripMenuItem(text) { Tag = glyph };
            if (action != null) item.Click += (s, e) => action();
            if (danger) item.ForeColor = MenuPaint.Red;
            Items.Add(item);
            return item;
        }

        protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
        {
            float scale = DeviceDpi / 96f;
            MinimumSize = new Size((int)(logicalWidth * scale), 0);
            Padding = new Padding(1, (int)(6 * scale), 1, (int)(6 * scale));
            foreach (ToolStripItem item in Items)
            {
                item.AutoSize = false;
                item.Size = new Size(MinimumSize.Width - 2, (int)((item is ToolStripSeparator ? 11 : 38) * scale));
            }
            base.OnOpening(e);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width < 20 || Height < 20) return;
            using (var path = RoundedButton.Outline(new Rectangle(-1, -1, Width + 2, Height + 2), DeviceDpi / 96f))
            {
                var previous = Region;
                Region = new Region(path);
                previous?.Dispose();
            }
        }
    }

    internal sealed class MenuPaint : ToolStripRenderer
    {
        internal static readonly Color Red = Color.FromArgb(190, 48, 61);
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Color.White);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outline = RoundedButton.Outline(e.ToolStrip.ClientRectangle, e.Graphics.DpiX / 96f))
            using (var pen = new Pen(Color.FromArgb(209, 219, 232))) e.Graphics.DrawPath(pen, outline);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int pad = (int)(14 * e.Graphics.DpiX / 96);
            using (var pen = new Pen(Color.FromArgb(229, 234, 242)))
                e.Graphics.DrawLine(pen, pad, e.Item.Height / 2, e.Item.Width - pad, e.Item.Height / 2);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var item = (ToolStripMenuItem)e.Item;
            if (!(item.Selected || item.Pressed || item.Checked)) return;
            float scale = e.Graphics.DpiX / 96f;
            var rect = new Rectangle(Point.Empty, item.Size);
            rect.Inflate(-(int)(5 * scale), -(int)(1 * scale));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundedButton.Outline(rect, scale))
            using (var fill = new SolidBrush(item.ForeColor == Red ? Color.FromArgb(255, 239, 241) :
                item.Selected || item.Pressed ? Color.FromArgb(231, 240, 255) : Color.FromArgb(242, 247, 255)))
                e.Graphics.FillPath(fill, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var item = (ToolStripMenuItem)e.Item;
            float scale = e.Graphics.DpiX / 96f;
            int x = (int)(43 * scale);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoPadding;
            Color ink = item.Checked ? RoundedButton.Accent : item.ForeColor;
            string symbol = item.Tag as string;
            if (!item.Checked && (symbol == "\uE8B7" || symbol == "\uE8B8" || symbol == "\uE91B"))
            {
                var g = e.Graphics;
                var state = g.Save();
                g.TranslateTransform(16 * scale, item.Height / 2f - 8 * scale);
                g.ScaleTransform(scale, scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = new Pen(Color.FromArgb(80, 103, 139), 1.25f) { LineJoin = LineJoin.Round })
                {
                    if (symbol == "\uE8B7")
                    {
                        g.DrawPolygon(pen, new[] { new Point(1, 2), new Point(6, 2), new Point(8, 4),
                            new Point(15, 4), new Point(15, 14), new Point(1, 14) });
                        g.DrawLine(pen, 1, 6, 15, 6);
                    }
                    else if (symbol == "\uE8B8")
                    {
                        g.DrawEllipse(pen, 2, 1, 12, 4);
                        g.DrawLine(pen, 2, 3, 2, 13);
                        g.DrawLine(pen, 14, 3, 14, 13);
                        g.DrawArc(pen, 2, 6, 12, 4, 0, 180);
                        g.DrawArc(pen, 2, 11, 12, 4, 0, 180);
                    }
                    else
                    {
                        g.DrawRectangle(pen, 1, 2, 14, 12);
                        g.DrawEllipse(pen, 9, 4, 2, 2);
                        g.DrawLines(pen, new[] { new Point(1, 12), new Point(6, 7), new Point(12, 14) });
                    }
                }
                g.Restore(state);
            }
            else using (var glyph = new Font("Segoe MDL2 Assets", 11))
                TextRenderer.DrawText(e.Graphics, item.Checked ? "\uE73E" : item.Tag as string, glyph,
                    new Rectangle((int)(6 * scale), 0, x - (int)(6 * scale), item.Height),
                    ink == Red || item.Checked ? ink : Color.FromArgb(80, 103, 139),
                    flags | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(e.Graphics, item.Text, item.Font,
                new Rectangle(x, 0, item.Width - x - (int)(22 * scale), item.Height), ink,
                flags | TextFormatFlags.EndEllipsis);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            float s = e.Graphics.DpiX / 96f, x = e.Item.Width - 20 * s, y = e.Item.Height / 2f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.SlateGray, 1.6f * s))
                e.Graphics.DrawLines(pen, new[] { new PointF(x - 2*s, y - 4*s), new PointF(x + 2*s, y), new PointF(x - 2*s, y + 4*s) });
        }
    }
}
