using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace FolderHeat
{
    internal static class PictureIcon
    {
        static readonly int[] Sizes = { 16, 24, 32, 48, 64, 96, 128, 256 };
        internal static string DirectoryPath => Path.Combine(Path.GetDirectoryName(Paths.Data), "pictures");

        internal static Bitmap ChooseImage(IWin32Window owner)
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "选择文件夹图标图片",
                Filter = "图片和图标|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico",
                RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return null;
                return Load(dialog.FileName);
            }
        }

        public static byte[] Pick(IWin32Window owner = null)
        {
            using (var image = ChooseImage(owner))
            {
                if (image == null) return null;
                using (var editor = new PictureEditor(image))
                    return editor.ShowDialog(owner) == DialogResult.OK ? editor.Result : null;
            }
        }

        public static bool IsPicture(string id) => id != null && id.Length == 68 &&
            id.StartsWith("img-", StringComparison.Ordinal) && id.Skip(4).All(Uri.IsHexDigit);

        public static string Resolve(string id)
        {
            if (!IsPicture(id)) throw new ArgumentException("无效的图片编号。");
            string path = Path.Combine(DirectoryPath, id + ".ico");
            if (!File.Exists(path)) throw new IOException("图片图标已丢失，请重新选择图片或还原图标。");
            return path;
        }

        public static byte[] Original(string path)
        {
            using (var image = Load(path)) return Encode(image);
        }

        static Bitmap Load(string path)
        {
            try
            {
                using (var ico = Path.GetExtension(path).Equals(".ico", StringComparison.OrdinalIgnoreCase)
                    ? new Icon(path, 256, 256) : null)
                using (Image image = ico == null ? Image.FromFile(path) : ico.ToBitmap())
                {
                    if (image.PropertyIdList.Contains(0x112))
                    {
                        var turns = new[] { 0, 0, 4, 2, 6, 5, 1, 7, 3 };
                        int orientation = image.GetPropertyItem(0x112).Value[0];
                        if (orientation < turns.Length) image.RotateFlip((RotateFlipType)turns[orientation]);
                    }
                    return new Bitmap(image);
                }
            }
            catch (Exception e) when (e is ArgumentException || e is OutOfMemoryException)
            {
                throw new InvalidDataException("无法读取图片，请选择有效的 PNG、JPEG、BMP、GIF 或 ICO 文件。", e);
            }
        }

        public static string Import(byte[] bytes)
        {
            string id;
            using (var sha = SHA256.Create())
                id = "img-" + BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            Directory.CreateDirectory(DirectoryPath);
            string dest = Path.Combine(DirectoryPath, id + ".ico");
            if (!File.Exists(dest))
            {
                string temp = dest + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllBytes(temp, bytes);
                    try { File.Move(temp, dest); }
                    catch (IOException) when (File.Exists(dest)) { }
                }
                finally { File.Delete(temp); }
            }
            return id;
        }

        internal static byte[] Encode(Image image)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)Sizes.Length);
                // Each ICO directory entry points to a transparent PNG frame.
                int offset = 6 + 16 * Sizes.Length;
                for (int i = 0; i < Sizes.Length; i++)
                {
                    int size = Sizes[i];
                    using (var frame = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                    using (var png = new MemoryStream())
                    {
                        using (var g = Graphics.FromImage(frame))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            double scale = (double)size / Math.Max(image.Width, image.Height);
                            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
                            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
                            g.DrawImage(image, new Rectangle((size - w) / 2, (size - h) / 2, w, h));
                        }
                        frame.Save(png, ImageFormat.Png);
                        stream.Position = 6 + i * 16;
                        writer.Write((byte)(size % 256));
                        writer.Write((byte)(size % 256));
                        writer.Write((ushort)0);
                        writer.Write((ushort)1);
                        writer.Write((ushort)32);
                        writer.Write((int)png.Length);
                        writer.Write(offset);
                        stream.Position = offset;
                        png.WriteTo(stream);
                        offset += (int)png.Length;
                    }
                }
                return stream.ToArray();
            }
        }
    }
}
