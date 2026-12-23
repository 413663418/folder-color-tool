using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace FolderHeat
{
    internal enum PictureMode { Peek, Sticker, Cover, Original }

    // Artwork coordinates use a 256-unit square. Render at 2x for smooth mask edges.
    internal static class FolderArt
    {
        internal static Color Tint(int index) => index == 2 ? Color.FromArgb(255, 193, 51) :
            Color.FromArgb(unchecked((int)0xff000000) | Palette.Colors[index]);

        static Color Blend(Color a, Color b, float amount) => Color.FromArgb(
            (int)(a.R + (b.R - a.R) * amount), (int)(a.G + (b.G - a.G) * amount),
            (int)(a.B + (b.B - a.B) * amount));

        static GraphicsPath Back()
        {
            var p = new GraphicsPath();
            p.AddBezier(10, 51, 10, 36, 16, 29, 30, 29);
            p.AddLine(30, 29, 86, 29);
            p.AddBezier(86, 29, 98, 29, 104, 50, 116, 50);
            p.AddLine(116, 50, 226, 50);
            p.AddBezier(226, 50, 241, 50, 246, 56, 246, 70);
            p.AddLine(246, 70, 238, 211);
            p.AddBezier(238, 211, 238, 223, 232, 229, 220, 229);
            p.AddLine(220, 229, 36, 229);
            p.AddBezier(36, 229, 24, 229, 18, 222, 18, 211);
            p.CloseFigure();
            return p;
        }

        static GraphicsPath Front(int y, int inset)
        {
            var p = new GraphicsPath();
            int l = inset, r = 256 - inset;
            p.AddBezier(l, y + 15, l, y + 5, l + 4, y, l + 15, y);
            p.AddLine(l + 15, y, r - 15, y);
            p.AddBezier(r - 15, y, r - 4, y, r, y + 5, r, y + 15);
            p.AddLine(r, y + 15, 238, 212);
            p.AddBezier(238, 212, 237, 224, 232, 230, 220, 230);
            p.AddLine(220, 230, 36, 230);
            p.AddBezier(36, 230, 24, 230, 19, 224, 18, 212);
            p.CloseFigure();
            return p;
        }

        static void PaintLayer(Graphics g, GraphicsPath path, Color top, Color bottom)
        {
            var area = path.GetBounds();
            area.Inflate(1, 1);
            using (var fill = new LinearGradientBrush(area, top, bottom, 90f))
            using (var edge = new Pen(Color.FromArgb(72, bottom), 1.6f))
            using (var light = new Pen(Color.FromArgb(95, Color.White), 2.5f) { Alignment = PenAlignment.Inset })
            {
                g.FillPath(fill, path);
                g.DrawPath(light, path);
                g.DrawPath(edge, path);
            }
        }

        static void DrawSubject(Graphics g, Image image, Rectangle rect, bool cutout, bool sticker)
        {
            if (!cutout)
            {
                using (var badge = new GraphicsPath())
                using (var edge = new Pen(Color.White, 4))
                {
                    badge.AddEllipse(rect);
                    g.FillPath(Brushes.White, badge);
                    var state = g.Save();
                    g.SetClip(badge, CombineMode.Intersect);
                    float factor = (float)rect.Width / Math.Min(image.Width, image.Height);
                    float w = factor * image.Width, h = factor * image.Height;
                    g.DrawImage(image, rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h);
                    g.Restore(state);
                    g.DrawPath(edge, badge);
                }
                return;
            }
            if (sticker)
            {
                using (var attr = new ImageAttributes())
                {
                    var matrix = new ColorMatrix { Matrix00 = 0, Matrix11 = 0, Matrix22 = 0,
                        Matrix40 = 1, Matrix41 = 1, Matrix42 = 1 };
                    attr.SetColorMatrix(matrix);
                    for (int i = 0; i < 16; i++)
                    {
                        double a = i * Math.PI / 8;
                        var shifted = rect;
                        shifted.Offset((int)Math.Round(4 * Math.Cos(a)), (int)Math.Round(4 * Math.Sin(a)));
                        g.DrawImage(image, shifted, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attr);
                    }
                }
            }
            g.DrawImage(image, rect);
        }

        public static Bitmap Render(Image image, bool cutout, PictureMode mode, int color, int zoom, int dx, int dy)
        {
            var canvas = new Bitmap(512, 512, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(canvas))
            {
                g.ScaleTransform(2, 2);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                bool peek = mode == PictureMode.Peek, cover = mode == PictureMode.Cover;
                bool original = mode == PictureMode.Original;
                float side = original ? 256 : peek ? 126 : 106;
                float fit = cover ? Math.Max(236f / image.Width, 146f / image.Height) :
                    side / Math.Max(image.Width, image.Height);
                int w = Math.Max(1, (int)Math.Round(image.Width * fit * zoom / 100));
                int h = Math.Max(1, (int)Math.Round(image.Height * fit * zoom / 100));
                if (!cutout && !cover && !original) w = h = (int)(side * zoom / 100);
                int centerY = original ? 128 : peek ? 121 : 158;
                var rect = new Rectangle(128 + dx - w / 2, centerY + dy - h / 2, w, h);
                if (original)
                {
                    g.DrawImage(image, rect);
                    return canvas;
                }

                var tint = Tint(color);
                var light = Blend(tint, Color.White, .42f);
                var dark = Blend(tint, Color.FromArgb(80, 36, 10), .28f);
                using (var back = Back())
                    PaintLayer(g, back, light, dark);

                if (peek)
                {
                    // Only the back and the low front cover enclose the subject.
                    var state = g.Save();
                    g.SetClip(new Rectangle(13, 0, 230, 151));
                    DrawSubject(g, image, rect, cutout, false);
                    g.Restore(state);
                    using (var front = Front(151, 14))
                        PaintLayer(g, front, light, tint);
                    return canvas;
                }

                using (var front = Front(86, 10))
                using (var lip = Front(74, 19))
                {
                    PaintLayer(g, lip, Color.White, Color.FromArgb(221, 227, 238));
                    PaintLayer(g, front, light, tint);
                    var state = g.Save();
                    g.SetClip(front);
                    if (cover) g.DrawImage(image, rect);
                    else DrawSubject(g, image, rect, cutout, true);
                    g.Restore(state);
                    if (cover)
                        using (var pen = new Pen(tint, 3f)) g.DrawPath(pen, front);
                }
            }
            return canvas;
        }
    }
}
