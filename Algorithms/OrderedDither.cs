using System;
using System.Collections.Generic;
using System.Linq;

namespace Pitta.Algorithms
{
    /// <summary>Threshold patterns for ordered dithering (besides the classic Bayer matrix).</summary>
    public enum OrderedPattern
    {
        /// <summary>Fine, even, organic grain without a visible grid (void-and-cluster blue noise).</summary>
        BlueNoise,

        /// <summary>Round dots that grow with darkness, on a 45° screen, like a newspaper halftone.</summary>
        ClusteredDot,

        /// <summary>A random threshold per pixel: gritty, analog noise.</summary>
        WhiteNoise,

        /// <summary>Horizontal lines that thicken with darkness.</summary>
        Scanlines,

        /// <summary>Diagonal lines that thicken with darkness.</summary>
        DiagonalHatch,
    }

    /// <summary>
    /// Ordered dithering with a threshold map: each pixel is pushed lighter or darker by its
    /// threshold, then mapped to the palette. Thresholds are in [0, 1); the darkest parts of a
    /// pattern (lowest thresholds) fill in first as the image gets darker.
    /// </summary>
    public static class OrderedDither
    {
        private static readonly Dictionary<OrderedPattern, float[,]> Maps = new Dictionary<OrderedPattern, float[,]>();
        private static readonly object MapLock = new object();

        public static Eto.Drawing.Bitmap Process(Eto.Drawing.Bitmap bmp, IList<Eto.Drawing.Color> palette, OrderedPattern pattern, PaletteMapping mapping = PaletteMapping.Nearest)
        {
            var lookup = new PaletteLookup(palette);
            float spread = 255f / Math.Max(1, lookup.Count - 1);
            float[,] map = pattern == OrderedPattern.WhiteNoise ? null : GetMap(pattern);

            int w = bmp.Width;
            int h = bmp.Height;
            var result = new Eto.Drawing.Bitmap(w, h, Eto.Drawing.PixelFormat.Format32bppRgba);

            using (var srcData = bmp.Lock())
            using (var dstData = result.Lock())
            {
                ImagePipelineUtils.EnsureFourBytesPerPixel(srcData);
                ImagePipelineUtils.EnsureFourBytesPerPixel(dstData);

                int srcStride = srcData.ScanWidth;
                int dstStride = dstData.ScanWidth;
                byte[] src = new byte[srcStride * h];
                byte[] dst = new byte[dstStride * h];
                System.Runtime.InteropServices.Marshal.Copy(srcData.Data, src, 0, src.Length);

                int mapW = map?.GetLength(1) ?? 1;
                int mapH = map?.GetLength(0) ?? 1;

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int si = (y * srcStride) + (x * 4);
                        byte b = src[si], g = src[si + 1], r = src[si + 2];

                        float t = map != null ? map[y % mapH, x % mapW] : WhiteNoise(x, y);
                        int p;
                        if (mapping == PaletteMapping.Ramp)
                        {
                            p = lookup.RampPick(PaletteLookup.Luminance(r, g, b), t);
                        }
                        else
                        {
                            float shift = (t - 0.5f) * spread;
                            p = lookup.Nearest(ImagePipelineUtils.Clamp((int)(r + shift)), ImagePipelineUtils.Clamp((int)(g + shift)), ImagePipelineUtils.Clamp((int)(b + shift)));
                        }

                        int di = (y * dstStride) + (x * 4);
                        dst[di] = lookup.B[p];
                        dst[di + 1] = lookup.G[p];
                        dst[di + 2] = lookup.R[p];
                        dst[di + 3] = src[si + 3];
                    }
                }

                System.Runtime.InteropServices.Marshal.Copy(dst, 0, dstData.Data, dst.Length);
            }
            return result;
        }

        /// <summary>The threshold map of a pattern (cached; built once).</summary>
        public static float[,] GetMap(OrderedPattern pattern)
        {
            lock (MapLock)
            {
                if (Maps.TryGetValue(pattern, out float[,] cached)) return cached;

                float[,] map;
                switch (pattern)
                {
                    case OrderedPattern.BlueNoise: map = BlueNoise.Generate(64, 1.5, 1234); break;
                    case OrderedPattern.ClusteredDot: map = ClusteredDot(8); break;
                    case OrderedPattern.Scanlines: map = Lines(8, diagonal: false); break;
                    case OrderedPattern.DiagonalHatch: map = Lines(8, diagonal: true); break;
                    default: throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null);
                }
                Maps[pattern] = map;
                return map;
            }
        }

        /// <summary>Deterministic per-pixel random threshold in [0, 1).</summary>
        private static float WhiteNoise(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393) ^ (uint)(y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>Ranks the cells of a w×h tile by a key (lowest key = lowest threshold).</summary>
        private static float[,] RankTile(int w, int h, Func<int, int, double> key)
        {
            var cells = new List<(int x, int y, double k)>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    cells.Add((x, y, key(x, y)));

            var map = new float[h, w];
            int rank = 0;
            foreach (var c in cells.OrderBy(c => c.k).ThenBy(c => c.y).ThenBy(c => c.x))
                map[c.y, c.x] = (rank++ + 0.5f) / cells.Count;
            return map;
        }

        private static readonly int[,] Bayer4 = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };

        private static float[,] ClusteredDot(int period)
        {
            // Dot centres at the tile corners (and, on a 45° screen, the tile centre)
            return RankTile(period, period, (x, y) =>
            {
                double u = (x + 0.5) / period * 2 * Math.PI;
                double v = (y + 0.5) / period * 2 * Math.PI;
                double f = Math.Cos(u) + Math.Cos(v);
                return -f + (Bayer4[y % 4, x % 4] * 1e-4);
            });
        }

        private static float[,] Lines(int period, bool diagonal)
        {
            // Pixels closest to the line centre darken first; a small Bayer term spreads the in-between tones along the line
            return RankTile(period, period, (x, y) =>
            {
                int along = diagonal ? (x + y) % period : y;
                double distance = Math.Abs((along + 0.5) - (period / 2.0));
                return distance + (Bayer4[y % 4, x % 4] / 32.0);
            });
        }
    }

    /// <summary>
    /// Blue-noise threshold map via Ulichney's void-and-cluster method on a torus, so the tile repeats seamlessly.
    /// </summary>
    internal static class BlueNoise
    {
        public static float[,] Generate(int size, double sigma, int seed)
        {
            int n = size * size;
            var kernel = new double[size, size];
            for (int dy = 0; dy < size; dy++)
                for (int dx = 0; dx < size; dx++)
                {
                    int wx = Math.Min(dx, size - dx), wy = Math.Min(dy, size - dy);
                    kernel[dy, dx] = Math.Exp(-((wx * wx) + (wy * wy)) / (2 * sigma * sigma));
                }

            var ones = new bool[n];
            var energy = new double[n];

            void Toggle(int index, bool on)
            {
                ones[index] = on;
                int px = index % size, py = index / size;
                double sign = on ? 1 : -1;
                for (int y = 0; y < size; y++)
                {
                    int dy = (y - py + size) % size;
                    int row = y * size;
                    for (int x = 0; x < size; x++)
                        energy[row + x] += sign * kernel[dy, (x - px + size) % size];
                }
            }

            int TightestCluster()
            {
                int best = -1; double max = double.MinValue;
                for (int i = 0; i < n; i++) if (ones[i] && energy[i] > max) { max = energy[i]; best = i; }
                return best;
            }

            int LargestVoid()
            {
                int best = -1; double min = double.MaxValue;
                for (int i = 0; i < n; i++) if (!ones[i] && energy[i] < min) { min = energy[i]; best = i; }
                return best;
            }

            // Initial pattern: ~10% random points, then relax until the tightest cluster is the largest void
            var random = new Random(seed);
            int initial = n / 10;
            for (int placed = 0; placed < initial;)
            {
                int i = random.Next(n);
                if (!ones[i]) { Toggle(i, true); placed++; }
            }
            for (int guard = 0; guard < n * 4; guard++)
            {
                int cluster = TightestCluster();
                Toggle(cluster, false);
                int gap = LargestVoid();
                if (gap == cluster) { Toggle(cluster, true); break; }
                Toggle(gap, true);
            }

            var rank = new int[n];
            var prototype = (bool[])ones.Clone();
            var prototypeEnergy = (double[])energy.Clone();

            // Phase 1: rank the initial points by removing the tightest cluster first
            for (int r = initial - 1; r >= 0; r--)
            {
                int cluster = TightestCluster();
                Toggle(cluster, false);
                rank[cluster] = r;
            }

            // Phase 2 and 3: from the initial pattern, fill the largest void until the tile is full
            Array.Copy(prototype, ones, n);
            Array.Copy(prototypeEnergy, energy, n);
            for (int r = initial; r < n; r++)
            {
                int gap = LargestVoid();
                Toggle(gap, true);
                rank[gap] = r;
            }

            var map = new float[size, size];
            for (int i = 0; i < n; i++)
                map[i / size, i % size] = (rank[i] + 0.5f) / n;
            return map;
        }
    }
}
