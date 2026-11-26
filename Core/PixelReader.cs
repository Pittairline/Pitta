using System;

namespace Pitta
{
    /// <summary>
    /// Fast read access to the pixels of an image.
    /// Eto's Bitmap.GetPixel locks the bitmap on every call, which is slow for large images.
    /// This clones the source once (leaving the input untouched), locks the clone once and
    /// reads pixels from the locked data. Colours are identical to Bitmap.GetPixel; a clone is
    /// used rather than drawing into a new bitmap, because drawing is slower and changes
    /// semi-transparent pixels of images converted from System.Drawing.
    /// Not thread-safe: read the pixels you need before going parallel.
    /// </summary>
    public sealed class PixelReader : IDisposable
    {
        private readonly Eto.Drawing.Bitmap _copy;
        private readonly Eto.Drawing.BitmapData _data;

        public PixelReader(Eto.Drawing.Bitmap source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            Width = source.Width;
            Height = source.Height;

            _copy = source.Clone();
            _data = _copy.Lock();
        }

        public int Width { get; }
        public int Height { get; }

        /// <summary>Returns the pixel colour, same as Eto's Bitmap.GetPixel.</summary>
        public Eto.Drawing.Color GetPixel(int x, int y) => _data.GetPixel(x, y);

        /// <summary>Returns the pixel colour as System.Drawing.Color (8-bit channels).</summary>
        public System.Drawing.Color GetSystemColor(int x, int y)
        {
            Eto.Drawing.Color pc = _data.GetPixel(x, y);
            return System.Drawing.Color.FromArgb((int)(pc.A * 255), (int)(pc.R * 255), (int)(pc.G * 255), (int)(pc.B * 255));
        }

        public void Dispose()
        {
            _data.Dispose();
            _copy.Dispose();
        }
    }
}
