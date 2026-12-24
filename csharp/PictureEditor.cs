using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FolderHeat
{
    internal sealed class PictureEditor : AppForm, IMessageFilter
    {
        Image source;
        bool ownsSource;
        readonly Timer refine = new Timer { Interval = 120 };
        readonly RoundedButton replace;
        Bitmap sample;
        bool cutout;
        readonly PictureBox preview = new PictureBox { BackColor = Color.White, Cursor = Cursors.SizeAll,
            SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "图标预览，可拖动图片" };
        readonly PictureBox[] small = new PictureBox[3];
        readonly Button[] modes = new Button[4], colors = new Button[8];
        readonly TrackBar[] sliders = new TrackBar[3];
        readonly Label[] numbers = new Label[3];
        readonly Label hint, tintTitle, zoomValue;
        readonly Panel fine = new Panel { Visible = false };
        readonly RoundedButton toggle, cutoutButton, apply;
        readonly Color accent = RoundedButton.Accent;
        PictureMode mode;
        int tint = 2;
        Color customTint;
        readonly ColorDot custom = new ColorDot(-1);
        Color CurrentTint => tint < 0 ? customTint : FolderArt.Tint(tint);
        bool updating;
        bool cutting, useCutout;
        Bitmap cutoutSample;
        string cutoutError;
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
            SetImage(image, false);
            refine.Tick += (s, e) => RenderPreview();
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
                b.SetBounds(320 + i * 44, 156, 42, 42);
                b.Click += (s, e) =>
                {
                    tint = index;
                    UpdateButtons();
                    RenderPreview();
                };
                colors[i] = b;
                Controls.Add(b);
            }

            custom.SetBounds(320 + colors.Length * 44, 156, 42, 42);
            custom.Click += (s, e) => Run(ChooseTint);
            Controls.Add(custom);

            toggle = ButtonAt(this, "精细调整", 320, 218, 110, ToggleFine);
            toggle.Mark = ButtonMark.Down;
            cutoutButton = ButtonAt(this, "一键抠图", 438, 218, 118, ToggleCutout);
            cutoutButton.ForeColor = accent;
            var reset = ButtonAt(this, "重置位置和大小", 564, 218, 152, () => SetTransform(100, 0, 0));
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
                slider.ValueChanged += (s, e) => { if (!updating) RenderPreview(true); };
            }

            replace = ButtonAt(this, "更换图片…", 320, 330, 110, ChangeImage, 40);
            replace.Secondary = true;
            replace.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            CancelButton = ButtonAt(this, "取消", 504, 330, 92, () => DialogResult = DialogResult.Cancel, 40);
            apply = ButtonAt(this, "应用", 606, 330, 110, () =>
            {
                if (refine.Enabled) RenderPreview();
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

        void SetImage(Image image, bool owned)
        {
            var next = new Bitmap(image, Fit(image, 640));
            if (ownsSource) source.Dispose();
            source = image;
            ownsSource = owned;
            sample?.Dispose();
            cutoutSample?.Dispose();
            cutoutSample = null;
            cutoutError = null;
            useCutout = cutout = false;
            sample = next;
            // Avoid treating interpolation at the outer edge of a JPEG as transparency.
            for (int y = 2; y < sample.Height - 2 && !cutout; y += 5)
                for (int x = 2; x < sample.Width - 2; x += 5)
                    if (sample.GetPixel(x, y).A < 32) { cutout = true; break; }

        }

        void ChangeImage()
        {
            var image = PictureIcon.ChooseImage(this);
            if (image == null) return;
            ReplaceImage(image);
        }

        void ReplaceImage(Bitmap image)
        {
            try { SetImage(image, true); }
            catch { image.Dispose(); throw; }
            UpdateButtons();
            RenderPreview();
        }

        Bitmap PreviewTint(Color color)
        {
            tint = -1;
            customTint = color;
            UpdateButtons();
            RenderPreview();
            return new Bitmap(preview.Image, 160, 160);
        }

        void ChooseTint()
        {
            int previous = tint;
            Color saved = customTint;
            bool accepted = false;
            try
            {
                using (var picker = new LivePalette(CurrentTint, null, PreviewTint))
                {
                    picker.StartPosition = FormStartPosition.Manual;
                    picker.Shown += (sender, args) =>
                    {
                        var area = Screen.FromControl(this).WorkingArea;
                        int x = preview.PointToScreen(new Point(preview.Width, 0)).X + 8;
                        picker.Location = new Point(Math.Max(area.Left, Math.Min(x, area.Right - picker.Width)),
                            Math.Max(area.Top, Math.Min(Top, area.Bottom - picker.Height)));
                    };
                    accepted = picker.ShowDialog(this) == DialogResult.OK;
                }
            }
            finally
            {
                if (!accepted)
                {
                    tint = previous;
                    customTint = saved;
                    UpdateButtons();
                    RenderPreview();
                }
            }
        }

        async void ToggleCutout()
        {
            if (cutting) return;
            cutoutError = null;
            if (cutoutSample != null)
            {
                useCutout = !useCutout;
                UpdateButtons();
                RenderPreview();
                return;
            }

            cutting = true;
            UpdateButtons();
            try
            {
                using (var input = new Bitmap(sample))
                {
                    var result = await Task.Run(() => PictureCutout.RemoveBackground(input));
                    if (IsDisposed || Disposing || DialogResult == DialogResult.Cancel)
                    {
                        result.Dispose();
                        return;
                    }
                    cutoutSample = result;
                    useCutout = true;
                    RenderPreview();
                }
            }
            catch (Exception e)
            {
                cutoutError = e is IOException || e is InvalidDataException || e is PlatformNotSupportedException
                    ? e.Message : "抠图失败，已保留当前预览。可以换一张照片重试。";
            }
            finally
            {
                cutting = false;
                if (!IsDisposed && !Disposing) UpdateButtons();
            }
        }

        void ToggleFine()
        {
            bool expand = !fine.Visible;
            int change = fine.Height + 10;
            if (!expand) fine.Hide();
            Height += expand ? change : -change;
            toggle.Mark = expand ? ButtonMark.Up : ButtonMark.Down;
            toggle.Invalidate();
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
            AdjustZoom((short)(m.WParam.ToInt64() >> 16), preview.PointToClient(point));
            return true;
        }

        static Size Fit(Image source, int side)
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
            custom.Enabled = mode != PictureMode.Original && !cutting;
            custom.Text = custom.Enabled && tint < 0 ? "✓" : "";
            tintTitle.Text = mode == PictureMode.Original ? "原图不使用文件夹颜色" :
                "文件夹颜色  ·  " + (tint < 0 ? "#" + (customTint.ToArgb() & 0xffffff).ToString("X6") : Palette.Labels[tint]);
            cutoutButton.Visible = mode == PictureMode.Peek && !cutout;
            cutoutButton.Enabled = !cutting;
            cutoutButton.Text = cutting ? "抠图中…" : useCutout ? "撤销抠图" : "一键抠图";
            replace.Enabled = !cutting;
            apply.Enabled = !cutting;
            hint.Text = new[] {
                cutting ? "正在本机识别主体…" : cutoutError ??
                    (cutout || useCutout ? "主体从前盖后方探出，可向上拖动露出更多。" : "点「一键抠图」，去掉背景并保留主体轮廓。"),
                cutout ? "沿透明轮廓添加白边，贴在文件夹正面。" : "照片裁成圆形贴纸，透明 PNG 可保留主体轮廓。",
                "图片铺在前盖上，拖动选择画面范围。",
                "保留图片本身，重置后等比居中显示。"
            }[(int)mode];
        }

        void AdjustZoom(int delta, Point cursor)
        {
            var scale = sliders[0];
            int steps = Math.Sign(delta) * Math.Max(1, Math.Abs(delta) / 120);
            int zoom = Math.Max(scale.Minimum, Math.Min(scale.Maximum, scale.Value + steps * 5));
            double ratio = (double)zoom / scale.Value;
            int centerY = mode == PictureMode.Original ? 128 : mode == PictureMode.Peek ? 121 : 158;
            double x = cursor.X * 256.0 / preview.Width - 128;
            double y = cursor.Y * 256.0 / preview.Height - centerY;
            SetTransform(zoom, (int)Math.Round(x + (sliders[1].Value - x) * ratio),
                (int)Math.Round(y + (sliders[2].Value - y) * ratio));
        }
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
            if (changed) RenderPreview(true);
        }

        void RenderPreview(bool fast = false)
        {
            for (int i = 0; i < sliders.Length; i++)
                numbers[i].Text = sliders[i].Value + (i == 0 ? "%" : "");
            zoomValue.Text = "缩放  " + numbers[0].Text;
            bool segmented = mode == PictureMode.Peek && useCutout;
            refine.Stop();
            var frame = FolderArt.Render(segmented ? cutoutSample : sample, cutout || segmented,
                mode, CurrentTint, sliders[0].Value, sliders[1].Value, sliders[2].Value, fast ? preview.Width : 0);
            var old = preview.Image;
            preview.Image = frame;
            if (fast)
            {
                old?.Dispose();
                preview.Update();
                refine.Start();
                return;
            }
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
                refine.Dispose();
                if (ownsSource) source.Dispose();
                Application.RemoveMessageFilter(this);
                sample?.Dispose();
                cutoutSample?.Dispose();
                preview.Image?.Dispose();
                foreach (var box in small) box?.Image?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
