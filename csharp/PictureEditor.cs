using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FolderHeat
{
    internal sealed class PictureEditor : AppForm, IMessageFilter
    {
        readonly Image source;
        readonly Bitmap sample;
        readonly bool cutout;
        readonly PictureBox preview = new PictureBox { BackColor = Color.White, Cursor = Cursors.SizeAll,
            SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "图标预览，可拖动图片" };
        readonly PictureBox[] small = new PictureBox[3];
        readonly Button[] modes = new Button[4], colors = new Button[8];
        readonly TrackBar[] sliders = new TrackBar[3];
        readonly Label[] numbers = new Label[3];
        readonly Label hint, tintTitle, zoomValue;
        readonly Panel fine = new Panel { Visible = false };
        readonly Button toggle;
        readonly Color accent = Color.FromArgb(41, 85, 198);
        PictureMode mode;
        int tint = 2;
        bool updating;
        Point start, offset;
        public byte[] Result { get; private set; }

        Label Caption(string text, int x, int y, int w, int h = 24)
        {
            var label = new Label { Text = text, Left = x, Top = y, Width = w, Height = h,
                TextAlign = ContentAlignment.MiddleLeft };
            Controls.Add(label);
            return label;
        }

        public PictureEditor(Image image)
        {
            source = image;
            sample = new Bitmap(source, Fit(640));
            // Avoid treating interpolation at the outer edge of a JPEG as transparency.
            for (int y = 2; y < sample.Height - 2 && !cutout; y += 5)
                for (int x = 2; x < sample.Width - 2; x += 5)
                    if (sample.GetPixel(x, y).A < 32) { cutout = true; break; }

            Text = "编辑文件夹图标";
            ClientSize = new Size(740, 406);
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            AutoScroll = true;
            Caption("实时预览", 24, 16, 104);
            Caption("拖动移位 · 滚轮缩放", 126, 16, 164).TextAlign = ContentAlignment.MiddleRight;
            preview.SetBounds(24, 50, 266, 266);
            preview.BackColor = Color.FromArgb(246, 248, 252);
            Controls.Add(preview);
            preview.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                start = e.Location;
                offset = new Point(sliders[1].Value, sliders[2].Value);
                preview.Capture = true;
            };
            preview.MouseMove += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || !preview.Capture) return;
                SetTransform(sliders[0].Value, offset.X + (e.X - start.X) * 256 / preview.Width,
                    offset.Y + (e.Y - start.Y) * 256 / preview.Height);
            };
            preview.MouseUp += (s, e) => preview.Capture = false;
            Shown += (s, e) => Application.AddMessageFilter(this);
            for (int i = 0; i < small.Length; i++)
            {
                int size = new[] { 64, 32, 16 }[i];
                int center = 68 + i * 88;
                var box = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
                box.SetBounds(center - size / 2, 351 - size / 2, size, size);
                small[i] = box;
                Controls.Add(box);
                Caption(size + " px", center - 40, 374, 80).TextAlign = ContentAlignment.MiddleCenter;
            }

            Caption("图标样式", 320, 16, 180);
            zoomValue = Caption("", 602, 16, 112);
            zoomValue.TextAlign = ContentAlignment.MiddleRight;
            zoomValue.ForeColor = Color.SlateGray;
            var titles = new[] { "探头", "贴纸", "封面", "原图" };
            for (int i = 0; i < modes.Length; i++)
            {
                int index = i;
                modes[i] = ButtonAt(this, titles[i], 320 + i * 101, 50, 94, () =>
                {
                    mode = (PictureMode)index;
                    UpdateButtons();
                    RenderPreview();
                }, 38);
            }
            hint = Caption("", 320, 94, 396, 28);
            tintTitle = Caption("文件夹颜色", 320, 128, 396);
            for (int i = 0; i < colors.Length; i++)
            {
                int index = i;
                var b = new ColorDot(i);
                b.SetBounds(320 + i * 50, 156, 42, 42);
                b.Click += (s, e) =>
                {
                    tint = index;
                    UpdateButtons();
                    RenderPreview();
                };
                colors[i] = b;
                Controls.Add(b);
            }

            toggle = ButtonAt(this, "▸  精细调整", 320, 218, 110, ToggleFine);
            toggle.FlatAppearance.BorderSize = 0;
            toggle.TextAlign = ContentAlignment.MiddleLeft;
            var reset = ButtonAt(this, "重置位置和大小", 564, 218, 152, () => SetTransform(100, 0, 0));
            reset.FlatAppearance.BorderSize = 0;
            reset.ForeColor = accent;
            fine.SetBounds(320, 256, 396, 123);
            Controls.Add(fine);
            for (int i = 0; i < 3; i++)
            {
                int y = i * 39;
                string label = new[] { "缩放", "水平", "垂直" }[i];
                fine.Controls.Add(Caption(label, 0, y, 50, 34));
                var slider = new TrackBar { Minimum = i == 0 ? 20 : -128, Maximum = i == 0 ? 300 : 128,
                    Value = i == 0 ? 100 : 0, TickStyle = TickStyle.None, SmallChange = 1,
                    LargeChange = 10, AutoSize = false, AccessibleName = label };
                slider.SetBounds(54, y + 4, 276, 32);
                sliders[i] = slider;
                fine.Controls.Add(slider);
                numbers[i] = Caption("", 331, y, 60, 32);
                fine.Controls.Add(numbers[i]);
                numbers[i].TextAlign = ContentAlignment.MiddleRight;
                slider.ValueChanged += (s, e) => { if (!updating) RenderPreview(); };
            }

            CancelButton = ButtonAt(this, "取消", 504, 330, 92, () => DialogResult = DialogResult.Cancel, 40);
            var apply = ButtonAt(this, "应用", 606, 330, 110, () =>
            {
                Result = PictureIcon.Encode(IsPlain ? source : preview.Image);
                DialogResult = DialogResult.OK;
            }, 40);
            apply.BackColor = accent;
            apply.ForeColor = Color.White;
            apply.FlatAppearance.BorderSize = 0;
            ((Button)CancelButton).Anchor = apply.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            AcceptButton = apply;
            UpdateButtons();
            RenderPreview();
        }

        void ToggleFine()
        {
            bool expand = !fine.Visible;
            int change = fine.Height + 10;
            if (!expand) fine.Hide();
            Height += expand ? change : -change;
            toggle.Text = expand ? "▾  精细调整" : "▸  精细调整";
            if (expand)
            {
                fine.Show();
                var screen = Screen.FromControl(this).WorkingArea;
                Top = Math.Max(screen.Top, Math.Min(Top, screen.Bottom - Height));
            }
        }

        // Wheel messages typically target the focused button, not the non-focusable preview.
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A || !Visible || !ContainsFocus) return false;
            var point = new Point((short)m.LParam.ToInt32(), (short)(m.LParam.ToInt32() >> 16));
            if (!preview.ClientRectangle.Contains(preview.PointToClient(point))) return false;
            AdjustZoom((short)(m.WParam.ToInt64() >> 16));
            return true;
        }

        Size Fit(int side)
        {
            float ratio = Math.Min(1, (float)side / Math.Max(source.Width, source.Height));
            return new Size(Math.Max(1, (int)Math.Round(source.Width * ratio)),
                Math.Max(1, (int)Math.Round(source.Height * ratio)));
        }

        bool IsPlain => mode == PictureMode.Original && sliders[0].Value == 100 &&
            sliders[1].Value == 0 && sliders[2].Value == 0;

        void UpdateButtons()
        {
            for (int i = 0; i < modes.Length; i++)
            {
                bool active = i == (int)mode;
                modes[i].BackColor = active ? accent : Color.White;
                modes[i].ForeColor = active ? Color.White : ForeColor;
            }
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i].Enabled = mode != PictureMode.Original;
                colors[i].Text = colors[i].Enabled && i == tint ? "✓" : "";
            }
            tintTitle.Text = mode == PictureMode.Original ? "原图不使用文件夹颜色" : "文件夹颜色  ·  " + Palette.Labels[tint];
            hint.Text = new[] {
                cutout ? "主体从前盖后方探出，可向上拖动露出更多。" : "照片以圆形露出，透明 PNG 可保留主体轮廓。",
                cutout ? "沿透明轮廓添加白边，贴在文件夹正面。" : "照片裁成圆形贴纸，透明 PNG 可保留主体轮廓。",
                "图片铺在前盖上，拖动选择画面范围。",
                "保留图片本身，重置后等比居中显示。"
            }[(int)mode];
        }

        void AdjustZoom(int delta) => SetTransform(sliders[0].Value + Math.Sign(delta) * 5,
            sliders[1].Value, sliders[2].Value);

        void SetTransform(int zoom, int x, int y)
        {
            int[] values = { zoom, x, y };
            updating = true;
            bool changed = false;
            for (int i = 0; i < sliders.Length; i++)
            {
                var s = sliders[i];
                int value = Math.Max(s.Minimum, Math.Min(s.Maximum, values[i]));
                changed |= value != s.Value;
                s.Value = value;
            }
            updating = false;
            if (changed) RenderPreview();
        }

        void RenderPreview()
        {
            for (int i = 0; i < sliders.Length; i++)
                numbers[i].Text = sliders[i].Value + (i == 0 ? "%" : "");
            zoomValue.Text = "缩放  " + numbers[0].Text;
            var frame = FolderArt.Render(sample, cutout, mode, tint, sliders[0].Value, sliders[1].Value, sliders[2].Value);
            var old = preview.Image;
            preview.Image = frame;
            foreach (var box in small)
            {
                var thumb = new Bitmap(box.Width, box.Height);
                using (var g = Graphics.FromImage(thumb))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(frame, 0, 0, thumb.Width, thumb.Height);
                }
                var prior = box.Image;
                box.Image = thumb;
                prior?.Dispose();
            }
            old?.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Application.RemoveMessageFilter(this);
                sample?.Dispose();
                preview.Image?.Dispose();
                foreach (var box in small) box?.Image?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
