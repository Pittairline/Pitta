using Grasshopper.Kernel.Types;
using Rhino.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Pitta
{
    public static class ImagePipelineUtils
    {
        // 1. Handles extracting and converting any image to Eto safely
        public static Eto.Drawing.Bitmap ExtractEtoBitmap(GH_ObjectWrapper wrapper, Action<string> warningCallback)
        {
            if (wrapper == null || wrapper.Value == null) return null;

            if (wrapper.Value is Eto.Drawing.Bitmap eBmp)
            {
                return eBmp;
            }
            else if (wrapper.Value is System.Drawing.Bitmap sBmp)
            {
                return EtoExtensions.ToEto(sBmp);
            }

            warningCallback?.Invoke("Input must be a valid System.Drawing.Bitmap or Eto.Drawing.Bitmap.");
            return null;
        }

        // 2. Converts Eto back to System.Drawing for output interoperability
        public static System.Drawing.Bitmap ConvertToSystemBitmap(Eto.Drawing.Bitmap etoBmp)
        {
            if (etoBmp == null) return null;
            using (var ms = new System.IO.MemoryStream())
            {
                etoBmp.Save(ms, Eto.Drawing.ImageFormat.Png);
                ms.Position = 0;
                return new System.Drawing.Bitmap(ms);
            }
        }

        // 3. Prepares a fallback palette if the user forgot to connect one
        public static List<Eto.Drawing.Color> ValidatePalette(List<System.Drawing.Color> sysPalette)
        {
            var etoPalette = new List<Eto.Drawing.Color>();

            if (sysPalette != null && sysPalette.Count > 0)
            {
                foreach (var sysCol in sysPalette)
                {
                    etoPalette.Add(new Eto.Drawing.Color(sysCol.R / 255f, sysCol.G / 255f, sysCol.B / 255f, sysCol.A / 255f));
                }
                return etoPalette;
            }

            // Fallback to Black & White
            return new List<Eto.Drawing.Color> { Eto.Drawing.Colors.Black, Eto.Drawing.Colors.White };
        }

        // 4. Handles rapid scaling via Eto Graphics
        public static Eto.Drawing.Bitmap ScaleBitmap(Eto.Drawing.Bitmap inputBmp, double scale)
        {
            if (scale >= 1.0) return new Eto.Drawing.Bitmap(inputBmp); // No scaling needed, return clone

            int newWidth = Math.Max(1, (int)(inputBmp.Width * scale));
            int newHeight = Math.Max(1, (int)(inputBmp.Height * scale));

            Eto.Drawing.Bitmap scaledBmp = new Eto.Drawing.Bitmap(newWidth, newHeight, Eto.Drawing.PixelFormat.Format32bppRgba);
            using (var graphics = new Eto.Drawing.Graphics(scaledBmp))
            {
                graphics.ImageInterpolation = Eto.Drawing.ImageInterpolation.Low;
                graphics.DrawImage(inputBmp, new Eto.Drawing.RectangleF(0, 0, newWidth, newHeight));
            }
            return scaledBmp;
        }
        
        // 5. Returns closest color in "cubic" RGB space
        public static Eto.Drawing.Color GetNearestColorEto(int r, int g, int b, List<Eto.Drawing.Color> palette)
        {
            float minDistance = float.MaxValue;
            Eto.Drawing.Color nearest = palette[0];

            // Check Euclidean distance against normalized Eto colors (0.0f - 1.0f range)
            foreach (var color in palette)
            {
                float dr = (color.R * 255f) - r;
                float dg = (color.G * 255f) - g;
                float db = (color.B * 255f) - b;
                float distance = (dr * dr) + (dg * dg) + (db * db);

                if (distance < minDistance)
                {
                    minDistance = distance;
                    nearest = color;
                }
            }
            return nearest;
        }
        public static int Clamp(int value)
        {
            if (value < 0) return 0;
            if (value > 255) return 255;
            return value;
        }
    }
}
