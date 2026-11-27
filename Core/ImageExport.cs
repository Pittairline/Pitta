using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace Pitta
{
    /// <summary>Saving images, optionally enlarged by a whole factor with hard pixel edges.</summary>
    internal static class ImageExport
    {
        public static readonly int[] SaveScales = { 1, 2, 4, 8 };

        /// <summary>
        /// Saves an Eto or System.Drawing bitmap. The format follows the extension (.png, .jpg/.jpeg, .bmp);
        /// without an extension it is saved as .png. Returns the path used.
        /// </summary>
        public static string Save(object image, string path, int scale)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (string.IsNullOrEmpty(ext))
            {
                ext = ".png";
                path += ext;
            }
            ImageFormat format = ext == ".jpg" || ext == ".jpeg" ? ImageFormat.Jpeg : ext == ".bmp" ? ImageFormat.Bmp : ImageFormat.Png;

            // A whole-number enlargement keeps every pixel a crisp square
            if (scale <= 1)
            {
                if (image is Bitmap sys)
                    sys.Save(path, format);
                else if (image is Eto.Drawing.Bitmap eto)
                    eto.Save(path, ext == ".jpg" || ext == ".jpeg" ? Eto.Drawing.ImageFormat.Jpeg : ext == ".bmp" ? Eto.Drawing.ImageFormat.Bitmap : Eto.Drawing.ImageFormat.Png);
                else
                    throw new InvalidOperationException("The input is not a bitmap.");
                return path;
            }

            Bitmap source = image as Bitmap;
            bool owned = false;
            if (source == null && image is Eto.Drawing.Bitmap etoImage)
            {
                source = ImagePipelineUtils.ConvertToSystemBitmap(etoImage);
                owned = true;
            }
            if (source == null) throw new InvalidOperationException("The input is not a bitmap.");

            try
            {
                using (Bitmap big = Enlarge(source, scale))
                    big.Save(path, format);
            }
            finally
            {
                if (owned) source.Dispose();
            }
            return path;
        }

        /// <summary>Nearest-neighbour enlargement by a whole factor.</summary>
        public static Bitmap Enlarge(Bitmap source, int factor)
        {
            var big = new Bitmap(source.Width * factor, source.Height * factor, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(big))
            using (var attributes = new ImageAttributes())
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(source, new Rectangle(0, 0, big.Width, big.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }
            return big;
        }
    }
}
