using System;
using System.Collections.Generic;

namespace Pitta.Algorithms
{
    public enum DiffusionKernel
    {
        FloydSteinberg,
        Atkinson,
        JarvisJudiceNinke
    }

    /// <summary>
    /// Error-diffusion dithering shared by the Floyd-Steinberg, Atkinson and
    /// Jarvis-Judice-Ninke components. The algorithms only differ in how the
    /// quantisation error is spread over the neighbouring pixels (the kernel).
    /// </summary>
    public static class ErrorDiffusion
    {
        private readonly struct Tap
        {
            public readonly int Dx;
            public readonly int Dy;
            public readonly float Weight;

            public Tap(int dx, int dy, float weight)
            {
                Dx = dx;
                Dy = dy;
                Weight = weight;
            }
        }

        //      X   7
        //  3   5   1     (/16)
        private static readonly Tap[] FloydSteinbergTaps =
        {
            new Tap(1, 0, 7f / 16f),
            new Tap(-1, 1, 3f / 16f), new Tap(0, 1, 5f / 16f), new Tap(1, 1, 1f / 16f),
        };

        //      X   1   1
        //  1   1   1
        //      1         (/8, only 6/8 of the error is spread)
        private static readonly Tap[] AtkinsonTaps =
        {
            new Tap(1, 0, 1f / 8f), new Tap(2, 0, 1f / 8f),
            new Tap(-1, 1, 1f / 8f), new Tap(0, 1, 1f / 8f), new Tap(1, 1, 1f / 8f),
            new Tap(0, 2, 1f / 8f),
        };

        //          X   7   5
        //  3   5   7   5   3
        //  1   3   5   3   1     (/48)
        private static readonly Tap[] JarvisJudiceNinkeTaps =
        {
            new Tap(1, 0, 7f / 48f), new Tap(2, 0, 5f / 48f),
            new Tap(-2, 1, 3f / 48f), new Tap(-1, 1, 5f / 48f), new Tap(0, 1, 7f / 48f), new Tap(1, 1, 5f / 48f), new Tap(2, 1, 3f / 48f),
            new Tap(-2, 2, 1f / 48f), new Tap(-1, 2, 3f / 48f), new Tap(0, 2, 5f / 48f), new Tap(1, 2, 3f / 48f), new Tap(2, 2, 1f / 48f),
        };

        private static Tap[] GetTaps(DiffusionKernel kernel)
        {
            switch (kernel)
            {
                case DiffusionKernel.FloydSteinberg: return FloydSteinbergTaps;
                case DiffusionKernel.Atkinson: return AtkinsonTaps;
                case DiffusionKernel.JarvisJudiceNinke: return JarvisJudiceNinkeTaps;
                default: throw new ArgumentOutOfRangeException(nameof(kernel), kernel, null);
            }
        }

        /// <summary>
        /// Dithers a 32bpp bitmap to the given palette. Alpha is copied from the source.
        /// </summary>
        public static Eto.Drawing.Bitmap Process(Eto.Drawing.Bitmap bmp, IList<Eto.Drawing.Color> palette, DiffusionKernel kernel)
        {
            Tap[] taps = GetTaps(kernel);
            var lookup = new PaletteLookup(palette);

            int w = bmp.Width;
            int h = bmp.Height;
            Eto.Drawing.Bitmap result = new Eto.Drawing.Bitmap(w, h, Eto.Drawing.PixelFormat.Format32bppRgba);

            // Lock pixels for high-speed reading and writing
            using (var srcData = bmp.Lock())
            using (var dstData = result.Lock())
            {
                ImagePipelineUtils.EnsureFourBytesPerPixel(srcData);
                ImagePipelineUtils.EnsureFourBytesPerPixel(dstData);

                int srcStride = srcData.ScanWidth;
                int dstStride = dstData.ScanWidth;

                byte[] srcValues = new byte[srcStride * h];
                byte[] dstValues = new byte[dstStride * h];

                System.Runtime.InteropServices.Marshal.Copy(srcData.Data, srcValues, 0, srcValues.Length);

                // Float buffers accumulate the diffused error over the image (memory order is B, G, R, A)
                float[] bufferR = new float[w * h];
                float[] bufferG = new float[w * h];
                float[] bufferB = new float[w * h];

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int index = (y * srcStride) + (x * 4);
                        bufferB[y * w + x] = srcValues[index];
                        bufferG[y * w + x] = srcValues[index + 1];
                        bufferR[y * w + x] = srcValues[index + 2];
                    }
                }

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int bufIdx = y * w + x;
                        int r = ImagePipelineUtils.Clamp((int)Math.Round(bufferR[bufIdx]));
                        int g = ImagePipelineUtils.Clamp((int)Math.Round(bufferG[bufIdx]));
                        int b = ImagePipelineUtils.Clamp((int)Math.Round(bufferB[bufIdx]));

                        int p = lookup.Nearest(r, g, b);
                        byte newR = lookup.R[p];
                        byte newG = lookup.G[p];
                        byte newB = lookup.B[p];

                        float errR = r - newR;
                        float errG = g - newG;
                        float errB = b - newB;

                        int srcIndex = (y * srcStride) + (x * 4);
                        int dstIndex = (y * dstStride) + (x * 4);
                        dstValues[dstIndex] = newB;
                        dstValues[dstIndex + 1] = newG;
                        dstValues[dstIndex + 2] = newR;
                        dstValues[dstIndex + 3] = srcValues[srcIndex + 3]; // Maintain Alpha

                        // Spread the error over the not-yet-processed neighbours
                        for (int t = 0; t < taps.Length; t++)
                        {
                            int nx = x + taps[t].Dx;
                            int ny = y + taps[t].Dy;
                            if (nx < 0 || nx >= w || ny >= h) continue;

                            int nIdx = ny * w + nx;
                            float weight = taps[t].Weight;
                            bufferR[nIdx] += errR * weight;
                            bufferG[nIdx] += errG * weight;
                            bufferB[nIdx] += errB * weight;
                        }
                    }
                }

                System.Runtime.InteropServices.Marshal.Copy(dstValues, 0, dstData.Data, dstValues.Length);
            }

            return result;
        }
    }
}
