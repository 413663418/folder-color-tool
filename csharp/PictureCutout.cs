using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace FolderHeat
{
    internal static class PictureCutout
    {
        const int Side = 320;
        const int Plane = Side * Side;
        static readonly Lazy<InferenceSession> Session = new Lazy<InferenceSession>(OpenSession);
        static readonly float[] Mean = { .485f, .456f, .406f }, Std = { .229f, .224f, .225f };

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        static InferenceSession OpenSession()
        {
            string architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
            if (architecture != "x64" && architecture != "arm64")
                throw new PlatformNotSupportedException("一键抠图需要 64 位 Windows。");
            string home = Path.GetDirectoryName(typeof(PictureCutout).Assembly.Location);
            string native = Path.Combine(home, "cutout", "win-" + architecture, "onnxruntime.dll");
            using (var resource = typeof(PictureCutout).Assembly.GetManifestResourceStream("u2netp.onnx"))
            {
                if (resource == null || !File.Exists(native))
                    throw new IOException("找不到抠图组件，请完整解压新版 ZIP 后再运行。");
                // Load the packaged CPU runtime by absolute path, with only trusted dependency search directories.
                if (LoadLibraryEx(native, IntPtr.Zero, 0x00000100 | 0x00001000) == IntPtr.Zero)
                    throw new IOException("无法启动抠图组件。请确认系统已安装 Microsoft Visual C++ 运行库。");
                using (var model = new MemoryStream())
                using (var options = new SessionOptions { IntraOpNumThreads = Math.Min(4, Environment.ProcessorCount) })
                {
                    resource.CopyTo(model);
                    return new InferenceSession(model.ToArray(), options);
                }
            }
        }

        // Pixels are in BGRA order. Work with the editor's bounded-size sample.
        static byte[] Pixels(Bitmap image)
        {
            var bytes = new byte[image.Width * image.Height * 4];
            var data = image.LockBits(new Rectangle(Point.Empty, image.Size),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int row = image.Width * 4;
                for (int y = 0; y < image.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), bytes, y * row, row);
                return bytes;
            }
            finally { image.UnlockBits(data); }
        }

        internal static Bitmap RemoveBackground(Bitmap source)
        {
            var session = Session.Value;
            var input = new float[3 * Plane];
            using (var scaled = new Bitmap(Side, Side, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(source, new Rectangle(0, 0, Side, Side));
                }
                var pixels = Pixels(scaled);
                int intensity = 1;
                for (int i = 0; i < pixels.Length; i += 4)
                    intensity = Math.Max(intensity, Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])));
                for (int channel = 0; channel < 3; channel++)
                    for (int i = 0; i < Plane; i++)
                        input[channel * Plane + i] = ((float)pixels[i * 4 + 2 - channel] / intensity - Mean[channel]) / Std[channel];
            }

            var tensor = new DenseTensor<float>(input, new[] { 1, 3, Side, Side });
            var entry = NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.First(), tensor);
            using (var result = session.Run(new[] { entry }, new[] { session.OutputMetadata.Keys.First() }))
                return ApplyMask(source, result.First().AsTensor<float>().ToArray());
        }

        static Bitmap ApplyMask(Bitmap source, float[] mask)
        {
            float min = mask.Min(), max = mask.Max();
            if (max < .25f || max - min < .2f)
                throw new InvalidDataException("没有识别到清楚的主体，可以试试背景更简单的照片。");

            int width = source.Width, height = source.Height;
            var pixels = Pixels(source);
            int left = width, top = height, right = 0, bottom = 0, foreground = 0, background = 0;
            for (int y = 0; y < height; y++)
            {
                double sy = Math.Max(0, (y + .5) * Side / height - .5);
                int y0 = (int)sy, y1 = Math.Min(y0 + 1, Side - 1);
                for (int x = 0; x < width; x++)
                {
                    double sx = Math.Max(0, (x + .5) * Side / width - .5);
                    int x0 = (int)sx, x1 = Math.Min(x0 + 1, Side - 1);
                    double a = mask[y0 * Side + x0], b = mask[y1 * Side + x0];
                    a += (mask[y0 * Side + x1] - a) * (sx - x0);
                    b += (mask[y1 * Side + x1] - b) * (sx - x0);
                    double confidence = (a + (b - a) * (sy - y0) - min) / (max - min);
                    int index = (y * width + x) * 4 + 3;
                    // Discard low-confidence background while keeping partially transparent edges.
                    int alpha = (int)Math.Round(pixels[index] * Math.Max(0, Math.Min(1, (confidence - .10) / .80)));
                    pixels[index] = (byte)alpha;
                    if (alpha < 20) { background++; continue; }
                    if (alpha > 220) foreground++;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x + 1);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y + 1);
                }
            }
            if (foreground < width * height / 200 + 1 || background < width * height / 100 + 1)
                throw new InvalidDataException("没有识别到清楚的主体，可以试试背景更简单的照片。");

            var bounds = Rectangle.FromLTRB(left, top, right, bottom);
            bounds.Inflate(3, 3);
            bounds.Intersect(new Rectangle(Point.Empty, source.Size));
            var output = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            try
            {
                var data = output.LockBits(new Rectangle(Point.Empty, output.Size),
                    ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < bounds.Height; y++)
                        Marshal.Copy(pixels, ((bounds.Top + y) * width + bounds.Left) * 4,
                            IntPtr.Add(data.Scan0, y * data.Stride), bounds.Width * 4);
                }
                finally { output.UnlockBits(data); }
                return output;
            }
            catch { output.Dispose(); throw; }
        }
    }
}
