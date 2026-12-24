using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FolderHeat
{
    internal sealed class LivePalette : AppForm
    {
        readonly Panel field = new Surface(), hue = new Surface();
        readonly PictureBox sample = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        readonly NumericUpDown[] rgb = new NumericUpDown[3];
        readonly TextBox hex = new TextBox { MaxLength = 7, CharacterCasing = CharacterCasing.Upper };
        readonly Action<Image, string> preview;
        readonly Func<Color, Bitmap> render;
        readonly Button apply;
        double h, s, v;
        bool syncing;
        public string Choice { get; private set; }

        sealed class Surface : Panel
        {
            public Surface() { DoubleBuffered = true; Cursor = Cursors.Cross; }
        }

        public LivePalette(Color initial, Action<Image,string> preview) : this(initial, preview, null) { }

        internal LivePalette(Color initial, Action<Image,string> preview, Func<Color, Bitmap> render)
        {
            this.preview = preview;
            this.render = render;
            Text = "自定义颜色";
            ClientSize = new Size(466, 342);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = MinimizeBox = false;
            BackColor = Color.White;
            LabelAt("拖动选色", 18, 10);
            LabelAt("实时预览", 336, 10);
            field.SetBounds(20, 40, 260, 188);
            hue.SetBounds(294, 40, 22, 188);
            sample.SetBounds(336, 54, 110, 110);
            Controls.AddRange(new Control[] { field, hue, sample, hex });
            hex.SetBounds(336, 183, 110, 26);
            hex.TextAlign = HorizontalAlignment.Center;
            for (int i = 0; i < 3; i++)
            {
                int x = 20 + i * 103;
                LabelAt("RGB"[i].ToString(), x, 245);
                var n = rgb[i] = new NumericUpDown { Maximum = 255 };
                n.SetBounds(x + 23, 245, 67, 26);
                Controls.Add(n);
                n.ValueChanged += (a,b) => {
                    if (!syncing) SetColor(Color.FromArgb((int)rgb[0].Value, (int)rgb[1].Value, (int)rgb[2].Value));
                };
            }
            var cancel = ButtonAt(this, "取消", 246, 290, 94, () => DialogResult = DialogResult.Cancel);
            apply = ButtonAt(this, "应用", 352, 290, 94, () => DialogResult = DialogResult.OK);
            apply.BackColor = RoundedButton.Accent;
            apply.ForeColor = Color.White;
            CancelButton = cancel;
            AcceptButton = apply;
            hex.TextChanged += (a,b) => {
                if (syncing) return;
                string code = hex.Text.TrimStart('#');
                apply.Enabled = Palette.Custom("rgb-" + code);
                hex.ForeColor = apply.Enabled ? ForeColor : Color.Firebrick;
                if (apply.Enabled) SetColor(ColorTranslator.FromHtml("#" + code), true);
            };
            field.Paint += (a,b) => DrawField(b.Graphics);
            hue.Paint += (a,b) => DrawHue(b.Graphics);
            field.MouseDown += Drag;
            field.MouseMove += Drag;
            hue.MouseDown += Drag;
            hue.MouseMove += Drag;
            SetColor(initial);
        }

        void LabelAt(string text, int x, int y)
        {
            Controls.Add(new Label { Text = text, Left = x, Top = y, AutoSize = true, Padding = new Padding(0,3,0,0) });
        }

        void SetColor(Color c, bool editing = false)
        {
            int max = Math.Max(c.R, Math.Max(c.G,c.B)), min = Math.Min(c.R, Math.Min(c.G,c.B));
            if (max != min) h = c.GetHue() / 360.0;
            s = max == 0 ? 0 : 1 - (double)min / max;
            v = max / 255.0;
            UpdateSample(c, editing);
        }

        Color FromHsv(double saturation, double value)
        {
            int Channel(int offset)
            {
                double k = (offset + h * 6) % 6;
                return (int)Math.Round(255 * value * (1 - saturation * Math.Max(0, Math.Min(1, Math.Min(k, 4-k)))));
            }
            return Color.FromArgb(Channel(5), Channel(3), Channel(1));
        }

        void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !((Control)sender).Capture) return;
            double y = Math.Max(0, Math.Min(1, e.Y / (double)(field.Height - 1)));
            if (sender == hue) h = y;
            else { s = Math.Max(0, Math.Min(1, e.X / (double)(field.Width - 1))); v = 1-y; }
            UpdateSample(FromHsv(s,v), false);
        }

        void UpdateSample(Color c, bool editing)
        {
            syncing = true;
            string code = (c.ToArgb() & 0xffffff).ToString("X6");
            Choice = "rgb-" + code;
            if (!editing) hex.Text = "#" + code;
            hex.ForeColor = ForeColor;
            apply.Enabled = true;
            rgb[0].Value = c.R; rgb[1].Value = c.G; rgb[2].Value = c.B;
            syncing = false;
            var old = sample.Image;
            sample.Image = render == null ? FolderArt.SolidBitmap(c, 160) : render(c);
            preview?.Invoke(sample.Image, "#" + code);
            old?.Dispose();
            field.Invalidate(); hue.Invalidate();
        }

        void DrawField(Graphics g)
        {
            var r = field.ClientRectangle;
            using (var x = new LinearGradientBrush(r, Color.White, FromHsv(1,1), 0f))
            using (var y = new LinearGradientBrush(r, Color.FromArgb(0,0,0,0), Color.Black, 90f))
            { g.FillRectangle(x,r); g.FillRectangle(y,r); }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float px = (float)(s*(r.Width-1)), py = (float)((1-v)*(r.Height-1));
            using (var p = new Pen(Color.White, 2)) g.DrawEllipse(p,px-6,py-6,12,12);
            g.DrawEllipse(Pens.Black,px-7,py-7,14,14);
        }

        void DrawHue(Graphics g)
        {
            var r = hue.ClientRectangle;
            using (var b = new LinearGradientBrush(r, Color.Red, Color.Red, 90f))
            {
                b.InterpolationColors = new ColorBlend {
                    Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta, Color.Red },
                    Positions = new[] { 0f,1f/6,2f/6,.5f,4f/6,5f/6,1f } };
                g.FillRectangle(b,r);
            }
            int y = (int)(h*(r.Height-1));
            g.DrawRectangle(Pens.Black,0,y-3,r.Width-1,6);
            using (var p = new Pen(Color.White,2)) g.DrawRectangle(p,1,y-2,r.Width-3,4);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { preview?.Invoke(null,null); sample.Image?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
