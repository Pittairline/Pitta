using System;
using System.Collections.Generic;

namespace Pitta.Algorithms
{
    /// <summary>
    /// A colour palette stored as exact 8-bit RGB values, with nearest-colour lookup
    /// (squared distance in RGB space; the first palette entry wins on ties).
    /// Writing these exact bytes keeps dithered pixels identical to the palette colours,
    /// so exact colour matching downstream (e.g. Dither to Plot's ExcludeColors) works.
    /// </summary>
    public sealed class PaletteLookup
    {
        public PaletteLookup(IList<Eto.Drawing.Color> palette)
        {
            if (palette == null || palette.Count == 0)
                throw new ArgumentException("Palette must contain at least one colour.", nameof(palette));

            int n = palette.Count;
            R = new byte[n];
            G = new byte[n];
            B = new byte[n];
            for (int i = 0; i < n; i++)
            {
                R[i] = ToByte(palette[i].R);
                G[i] = ToByte(palette[i].G);
                B[i] = ToByte(palette[i].B);
            }
        }

        public int Count => R.Length;
        public byte[] R { get; }
        public byte[] G { get; }
        public byte[] B { get; }

        /// <summary>Index of the palette colour closest to the given 0-255 RGB value.</summary>
        public int Nearest(int r, int g, int b)
        {
            int best = 0;
            int minDistance = int.MaxValue;
            for (int i = 0; i < R.Length; i++)
            {
                int dr = R[i] - r;
                int dg = G[i] - g;
                int db = B[i] - b;
                int distance = (dr * dr) + (dg * dg) + (db * db);
                if (distance < minDistance)
                {
                    minDistance = distance;
                    best = i;
                }
            }
            return best;
        }

        private static byte ToByte(float channel) => (byte)Math.Max(0, Math.Min(255, Math.Round(channel * 255f)));
    }
}
