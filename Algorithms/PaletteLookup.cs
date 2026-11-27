using System;
using System.Collections.Generic;

namespace Pitta.Algorithms
{
    /// <summary>How image colours are mapped onto a palette.</summary>
    public enum PaletteMapping
    {
        /// <summary>The palette colour nearest in RGB (the original behaviour).</summary>
        Nearest = 0,

        /// <summary>
        /// The palette sorted dark to light, and the image's brightness dithered along it:
        /// shadows get the darkest colour, highlights the lightest. Suits colourful palettes on grey images.
        /// </summary>
        Ramp = 1,
    }

    /// <summary>
    /// A colour palette stored as exact 8-bit RGB values, with nearest-colour lookup
    /// (squared distance in RGB space; the first palette entry wins on ties) and lookup by brightness.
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
            L = new int[n];
            for (int i = 0; i < n; i++)
            {
                R[i] = ToByte(palette[i].R);
                G[i] = ToByte(palette[i].G);
                B[i] = ToByte(palette[i].B);
                L[i] = Luminance(R[i], G[i], B[i]);
            }
            BuildRamp();
        }

        // For each brightness 0-255: the palette levels just below and above it, and how far up it is
        private readonly int[] _rampLo = new int[256];
        private readonly int[] _rampHi = new int[256];
        private readonly float[] _rampFraction = new float[256];

        private void BuildRamp()
        {
            // Palette sorted dark to light; colours of equal brightness keep the first one
            var levels = new List<int>();
            for (int i = 0; i < L.Length; i++)
            {
                int existing = levels.FindIndex(k => L[k] == L[i]);
                if (existing < 0) levels.Add(i);
            }
            levels.Sort((a, b) => L[a] != L[b] ? L[a].CompareTo(L[b]) : a.CompareTo(b));

            int step = 0;
            for (int v = 0; v < 256; v++)
            {
                while (step < levels.Count - 1 && L[levels[step + 1]] <= v) step++;
                int lo = levels[step];
                int hi = step < levels.Count - 1 ? levels[step + 1] : lo;
                _rampLo[v] = lo;
                _rampHi[v] = hi;
                _rampFraction[v] = (hi == lo || v <= L[lo]) ? 0f : (v - L[lo]) / (float)(L[hi] - L[lo]);
            }
        }

        /// <summary>
        /// Ramp mapping for ordered dithering: a brightness between two palette levels takes the lighter
        /// one where it is further up than the threshold (0-1). Brightness on a palette level stays solid,
        /// and palettes with uneven steps still dither evenly between neighbours.
        /// </summary>
        public int RampPick(int luminance, float threshold)
        {
            int v = luminance < 0 ? 0 : luminance > 255 ? 255 : luminance;
            return _rampFraction[v] > threshold ? _rampHi[v] : _rampLo[v];
        }

        public int Count => R.Length;
        public byte[] R { get; }
        public byte[] G { get; }
        public byte[] B { get; }

        /// <summary>Brightness of each palette colour, 0-255.</summary>
        public int[] L { get; }

        /// <summary>Perceived brightness (Rec. 601 luma), 0-255.</summary>
        public static int Luminance(int r, int g, int b) => ((299 * r) + (587 * g) + (114 * b) + 500) / 1000;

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

        /// <summary>Index of the palette colour whose brightness is closest to the given 0-255 brightness.</summary>
        public int NearestByLuminance(int luminance)
        {
            int best = 0;
            int minDistance = int.MaxValue;
            for (int i = 0; i < L.Length; i++)
            {
                int d = Math.Abs(L[i] - luminance);
                if (d < minDistance)
                {
                    minDistance = d;
                    best = i;
                }
            }
            return best;
        }

        private static byte ToByte(float channel) => (byte)Math.Max(0, Math.Min(255, Math.Round(channel * 255f)));
    }
}
