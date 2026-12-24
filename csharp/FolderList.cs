using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace FolderHeat
{
    internal sealed class ColorDot : Button
    {
        public Color Ink;
        readonly bool rainbow;
        public ColorDot(int index)
        {
            rainbow = index < 0; Ink = rainbow ? RoundedButton.Accent : FolderArt.Tint(index);
            AccessibleName = rainbow ? "自定义颜色" : Palette.Labels[index] + "色";
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent.BackColor);
            int d = Math.Min(Width, Height) * 7 / 10;
            var rect = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
            if (rainbow && Enabled)
            {
                var points = new PointF[12];
                for (int i = 0; i < points.Length; i++)
                {
                    double angle = i * Math.PI / 6;
                    points[i] = new PointF(rect.Left + d * (.5f + .55f * (float)Math.Cos(angle)),
                        rect.Top + d * (.5f + .55f * (float)Math.Sin(angle)));
                }
                using (var brush = new PathGradientBrush(points))
                {
                    brush.CenterColor = Color.FromArgb(100,80,180);
                    brush.SurroundColors = new[] { Color.OrangeRed, Color.Orange, Color.Gold, Color.YellowGreen,
                        Color.LimeGreen, Color.MediumTurquoise, Color.DeepSkyBlue, Color.RoyalBlue, Color.Blue,
                        Color.BlueViolet, Color.Magenta, Color.DeepPink };
                    g.FillEllipse(brush, rect);
                }
                float x = rect.Left + d/2f, y = rect.Top + d/2f, arm = d*.21f;
                using (var p = new Pen(Color.White, d*.09f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(p,x-arm,y,x+arm,y);
                    g.DrawLine(p,x,y-arm,x,y+arm);
                }
            }
            else using (var fill = new SolidBrush(Enabled ? Ink : Color.LightGray)) g.FillEllipse(fill, rect);
            if (Text != "" || Focused || ClientRectangle.Contains(PointToClient(MousePosition)))
            {
                rect.Inflate(3, 3);
                using (var pen = new Pen(Text != "" ? Color.FromArgb(43, 63, 96) : Ink, 2))
                    g.DrawEllipse(pen, rect);
            }
        }
    }

    internal sealed class FolderList : ListView
    {
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();
        readonly ImageList spacer = new ImageList();
        readonly Font title;
        int hot = -1;
        Image preview;
        string previewCode;
        internal void Preview(Image image, string code)
        {
            preview = image;
            previewCode = code;
            Invalidate();
        }
        int U(int n) => (int)Math.Round(n * DeviceDpi / 96.0);
        public string EmptyText = "拖入文件夹，或点击上方「添加文件夹」";
        public FolderList()
        {
            DoubleBuffered = OwnerDraw = true;
            View = View.Details;
            HeaderStyle = ColumnHeaderStyle.None;
            FullRowSelect = MultiSelect = AllowDrop = true;
            HideSelection = false;
            BorderStyle = BorderStyle.None;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(30, 45, 68);
            title = new Font("Microsoft YaHei UI", 10, FontStyle.Bold);
            Columns.Add("文件夹");
            SmallImageList = spacer;
            HandleCreated += (s, e) => { spacer.ImageSize = new Size(1, Math.Min(256, U(66))); FitColumn(); };
            Resize += (s, e) => FitColumn();
            MouseLeave += (s, e) => SetHot(-1);
            MouseMove += (s, e) => SetHot(GetItemAt(e.X, e.Y)?.Index ?? -1);
            DrawColumnHeader += (s, e) => e.DrawDefault = true;
            DrawSubItem += DrawRow;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowScrollBar(IntPtr handle, int bar, bool show);

        public void FitColumn()
        {
            if (!IsHandleCreated || Columns.Count == 0) return;
            int reserve = Items.Count * spacer.ImageSize.Height > ClientSize.Height ?
                SystemInformation.VerticalScrollBarWidth : 0;
            int width = Math.Max(1, Width - reserve - 4);
            if (Columns[0].Width != width) Columns[0].Width = width;
            // The native list sometimes keeps a stale horizontal bar after the vertical one appears.
            if (width <= ClientSize.Width && ClientSize.Height < Height)
                ShowScrollBar(Handle, 0, false);
        }

        void SetHot(int index)
        {
            if (hot == index) return;
            hot = index;
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            // Handle the checkbox and row menu before native selection clears the other rows.
            if (m.Msg == 0x201 || m.Msg == 0x203)
            {
                int x = (short)m.LParam.ToInt32(), y = (short)(m.LParam.ToInt32() >> 16);
                var item = GetItemAt(x, y);
                if (item != null && (x < U(42) || x >= ClientSize.Width - U(72)))
                {
                    if (m.Msg == 0x203) return;
                    Focus();
                    item.Focused = true;
                    if (x < U(42)) item.Selected = !item.Selected;
                    else
                    {
                        if (!item.Selected) { SelectedItems.Clear(); item.Selected = true; }
                        ContextMenuStrip?.Show(this, new Point(x, y));
                    }
                    return;
                }
            }
            base.WndProc(ref m);
            if (m.Msg == 5 && IsHandleCreated && !IsDisposed) FitColumn();
            if (m.Msg == 0xF && Items.Count == 0 && IsHandleCreated && !IsDisposed)
                using (var g = CreateGraphics())
                    TextRenderer.DrawText(g, EmptyText, Font, ClientRectangle, Color.SlateGray,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        // The bundled and generated ICOs both contain PNG frames. Decode once without
        // holding the source file open or writing a new icon to the user directory.
        Bitmap IconFor(string key)
        {
            if (icons.TryGetValue(key, out Bitmap found)) return found;
            Bitmap result = null;
            try
            {
                using (var input = PictureIcon.IsPicture(key)
                    ? File.OpenRead(PictureIcon.Resolve(key))
                    : Palette.Custom(key) ? (Stream)new MemoryStream(FolderArt.SolidIcon(key))
                    : Assembly.GetExecutingAssembly().GetManifestResourceStream(key + ".ico"))
                using (var reader = new BinaryReader(input))
                {
                    input.Position = 4;
                    int count = reader.ReadUInt16();
                    if (count == 0 || count > 64) throw new InvalidDataException();
                    for (int i = 0; i < count; i++)
                    {
                        input.Position = 6 + i * 16;
                        int size = reader.ReadByte();
                        if (size != 0 && size < U(42) && i + 1 < count) continue;
                        input.Position += 7;
                        int length = reader.ReadInt32();
                        input.Position = reader.ReadInt32();
                        if (length < 1 || length > 2097152) throw new InvalidDataException();
                        using (var bytes = new MemoryStream(reader.ReadBytes(length)))
                        using (var image = Image.FromStream(bytes))
                            result = new Bitmap(image, U(42), U(42));
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is ArgumentException ||
                ex is UnauthorizedAccessException || ex is OutOfMemoryException) { }
            icons[key] = result;
            return result;
        }

        void DrawRow(object sender, DrawListViewSubItemEventArgs e)
        {
            var g = e.Graphics;
            var r = e.Bounds;
            int mid = r.Top + r.Height / 2;
            bool selected = e.Item.Selected, hover = hot == e.ItemIndex;
            Color muted = Color.FromArgb(100, 116, 139);
            var stripe = e.ItemIndex % 2 == 0 ? BackColor : Color.FromArgb(243, 246, 251);
            using (var brush = new SolidBrush(selected ? Color.FromArgb(221, 234, 255) :
                hover ? Color.FromArgb(232, 241, 255) : stripe)) g.FillRectangle(brush, r);
            if (selected)
                using (var marker = new SolidBrush(RoundedButton.Accent))
                    g.FillRectangle(marker, r.Left, r.Top + U(7), U(3), r.Height - U(14));
            var box = new Rectangle(U(13), mid - U(8), U(16), U(16));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (selected)
            {
                using (var fill = new SolidBrush(Color.FromArgb(48, 93, 204))) g.FillRectangle(fill, box);
                using (var tick = new Pen(Color.White, U(2))) g.DrawLines(tick, new[] {
                    new Point(U(16), mid), new Point(U(20), mid + U(4)), new Point(U(26), mid - U(4)) });
            }
            else using (var pen = new Pen(Color.FromArgb(171, 185, 204))) g.DrawRectangle(pen, box);
            bool live = selected && preview != null; var icon = live ? null : IconFor(e.Item.ImageKey);
            if (live) g.DrawImage(preview, U(43), mid - U(21), U(42), U(42)); else if (icon != null) g.DrawImageUnscaled(icon, U(43), mid - U(21));
            int x = U(99), width = Math.Max(1, r.Width - x - U(192));
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, e.Item.Text, title, new Rectangle(x, mid - U(24), width, U(25)),
                ForeColor, flags | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, (string)e.Item.Tag, Font, new Rectangle(x, mid, width, U(23)),
                muted, flags | TextFormatFlags.PathEllipsis);
            TextRenderer.DrawText(g, live ? previewCode : e.Item.ToolTipText, Font, new Rectangle(r.Right - U(188), mid - U(13), U(108), U(26)),
                muted, flags | TextFormatFlags.Right);
            if (hover || selected)
            {
                var area = new Rectangle(r.Right - U(68), mid - U(15), U(58), U(30));
                using (var outline = RoundedButton.Outline(area, DeviceDpi / 96f))
                using (var border = new Pen(Color.FromArgb(203, 213, 225), DeviceDpi / 96f))
                {
                    g.FillPath(Brushes.White, outline);
                    g.DrawPath(border, outline);
                }
                TextRenderer.DrawText(g, "操作", Font, area, ForeColor, flags | TextFormatFlags.HorizontalCenter);
            }
            if (Focused && e.Item.Focused && !selected) e.DrawFocusRectangle(r);
        }

        public void ResetIcons()
        {
            foreach (var icon in icons.Values) icon?.Dispose();
            icons.Clear();
            hot = -1;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ResetIcons(); title.Dispose(); spacer.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
