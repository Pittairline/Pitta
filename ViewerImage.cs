using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Pitta
{
    /// <summary>
    /// Display copy of an image for the Internal Viewer. Stored as premultiplied 32-bit, which GDI+
    /// draws fastest, plus successively halved copies so a large image can be drawn zoomed out
    /// on every canvas repaint without resampling the full-size image each time.
    /// </summary>
    internal sealed class ViewerImage : IDisposable
    {
        private const int MinLevelSize = 32;
        private const int MaxLevels = 12;

        private readonly List<Bitmap> _levels = new List<Bitmap>();

        /// <summary>Copies <paramref name="source"/>; the caller keeps ownership of it.</summary>
        public ViewerImage(Image source)
        {
            Width = source.Width;
            Height = source.Height;

            Bitmap current = Copy(source, Width, Height, InterpolationMode.NearestNeighbor);
            _levels.Add(current);

            while (Math.Max(current.Width, current.Height) > MinLevelSize * 2 && _levels.Count < MaxLevels)
            {
                current = Copy(current, Math.Max(1, current.Width / 2), Math.Max(1, current.Height / 2), InterpolationMode.HighQualityBilinear);
                _levels.Add(current);
            }
        }

        public int Width { get; }
        public int Height { get; }

        /// <summary>
        /// The copy to draw when one image pixel covers <paramref name="devicePixelsPerImagePixel"/>
        /// screen pixels: full size when zoomed in, a halved copy when zoomed out.
        /// </summary>
        public Bitmap SelectLevel(double devicePixelsPerImagePixel)
        {
            int level = 0;
            double ratio = devicePixelsPerImagePixel;
            while (ratio < 0.5 && level < _levels.Count - 1)
            {
                ratio *= 2.0;
                level++;
            }
            return _levels[level];
        }

        private static Bitmap Copy(Image source, int width, int height, InterpolationMode mode)
        {
            var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (var attributes = new ImageAttributes())
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = mode;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                attributes.SetWrapMode(WrapMode.TileFlipXY); // no dark seams at the edges
                g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }
            return bmp;
        }

        public void Dispose()
        {
            foreach (Bitmap level in _levels)
                level.Dispose();
            _levels.Clear();
        }
    }
}
