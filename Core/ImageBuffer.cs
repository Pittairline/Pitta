using System;
using System.Runtime.InteropServices;

using Pitta.Algorithms;

namespace Pitta
{
    /// <summary>
    /// An image as tightly packed 8-bit pixels in the byte order the other pixel loops use
    /// (blue, green, red, alpha), for components that combine images pixel by pixel.
    /// </summary>
    internal sealed class ImageBuffer
    {
        public ImageBuffer(int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new byte[width * height * 4];
        }

        public int Width { get; }
        public int Height { get; }
        public byte[] Pixels { get; }

        /// <summary>
        /// Reads an image at the given size, resizing it if it differs: smoothly for pictures, or with
        /// nearest neighbour for data such as a depth pass, whose values must not be blended.
        /// </summary>
        public static ImageBuffer Read(Eto.Drawing.Bitmap image, int width, int height, bool smooth)
        {
            var buffer = new ImageBuffer(width, height);
            bool resize = image.Width != width || image.Height != height;
            Eto.Drawing.Bitmap source = resize ? Resize(image, width, height, smooth) : image;
            try
            {
                if (buffer.TryCopyFrom(source)) return buffer;

                // Not 32-bit (e.g. a 24-bit JPEG): redraw it as 32-bit first
                using (Eto.Drawing.Bitmap redrawn = Resize(source, width, height, smooth))
                {
                    if (!buffer.TryCopyFrom(redrawn))
                        throw new InvalidOperationException("Could not read the image as 32-bit pixels.");
                }
                return buffer;
            }
            finally
            {
                if (resize) source.Dispose();
            }
        }

        private bool TryCopyFrom(Eto.Drawing.Bitmap source)
        {
            using (Eto.Drawing.BitmapData data = source.Lock())
            {
                if (data.BytesPerPixel != 4) return false;
                int rowBytes = Width * 4;
                for (int y = 0; y < Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Data, y * data.ScanWidth), Pixels, y * rowBytes, rowBytes);
                return true;
            }
        }

        /// <summary>A new 32-bit bitmap with these pixels.</summary>
        public Eto.Drawing.Bitmap ToBitmap()
        {
            var result = new Eto.Drawing.Bitmap(Width, Height, Eto.Drawing.PixelFormat.Format32bppRgba);
            using (Eto.Drawing.BitmapData data = result.Lock())
            {
                ImagePipelineUtils.EnsureFourBytesPerPixel(data);
                int rowBytes = Width * 4;
                for (int y = 0; y < Height; y++)
                    Marshal.Copy(Pixels, y * rowBytes, IntPtr.Add(data.Data, y * data.ScanWidth), rowBytes);
            }
            return result;
        }

        /// <summary>Brightness (Rec. 601 luma, 0-255) of the pixel starting at byte <paramref name="i"/>.</summary>
        public int Luminance(int i) => PaletteLookup.Luminance(Pixels[i + 2], Pixels[i + 1], Pixels[i]);

        public static Eto.Drawing.Bitmap Resize(Eto.Drawing.Bitmap image, int width, int height, bool smooth)
        {
            var result = new Eto.Drawing.Bitmap(width, height, Eto.Drawing.PixelFormat.Format32bppRgba);
            using (var graphics = new Eto.Drawing.Graphics(result))
            {
                graphics.ImageInterpolation = smooth ? Eto.Drawing.ImageInterpolation.High : Eto.Drawing.ImageInterpolation.None;
                if (!smooth) graphics.PixelOffsetMode = Eto.Drawing.PixelOffsetMode.Half;
                graphics.DrawImage(image, new Eto.Drawing.RectangleF(0, 0, width, height));
            }
            return result;
        }
    }
}
