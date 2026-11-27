using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Pitta.Algorithms
{
    public static class Bayer
    {
        public static Eto.Drawing.Bitmap ProcessBayerDitheringEto(Eto.Drawing.Bitmap bmp, int dim, List<Eto.Drawing.Color> palette, PaletteMapping mapping = PaletteMapping.Nearest)
        {
            bool ramp = mapping == PaletteMapping.Ramp;
            int[,] bayer = GenerateBayerMatrix(dim);
            float nSquared = dim * dim;
            var lookup = new PaletteLookup(palette);

            // Precompute threshold map normalized between -0.5 and 0.5
            float[,] thresholds = new float[dim, dim];
            for (int y = 0; y < dim; y++)
            {
                for (int x = 0; x < dim; x++)
                {
                    thresholds[y, x] = (bayer[y, x] / nSquared) - 0.5f;
                }
            }

            int w = bmp.Width;
            int h = bmp.Height;
            Eto.Drawing.Bitmap result = new Eto.Drawing.Bitmap(w, h, Eto.Drawing.PixelFormat.Format32bppRgba);

            // Lock pixels for cross-platform high-speed writing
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

                float spread = 255.0f / Math.Max(1, palette.Count - 1);

                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int index = (y * srcStride) + (x * 4);

                        // Format32bppRgba standard memory order is usually R, G, B, A
                        byte b = srcValues[index];       // Index 0 is Blue
                        byte g = srcValues[index + 1];   // Index 1 is Green
                        byte r = srcValues[index + 2];   // Index 2 is Red
                        byte a = srcValues[index + 3];   // Index 3 is Alpha

                        // Apply ordered dithering shift
                        float threshold = thresholds[y % dim, x % dim] * spread;

                        // Find closest color in the palette (by RGB, or by brightness for Ramp mapping)
                        int p;
                        if (ramp)
                        {
                            // Matrix cell as a threshold in (0, 1), centred in its step
                            float t = thresholds[y % dim, x % dim] + 0.5f + (0.5f / nSquared);
                            p = lookup.RampPick(PaletteLookup.Luminance(r, g, b), t);
                        }
                        else
                        {
                            int newR = ImagePipelineUtils.Clamp((int)(r + threshold));
                            int newG = ImagePipelineUtils.Clamp((int)(g + threshold));
                            int newB = ImagePipelineUtils.Clamp((int)(b + threshold));
                            p = lookup.Nearest(newR, newG, newB);
                        }

                        int dstIndex = (y * dstStride) + (x * 4);
                        dstValues[dstIndex] = lookup.B[p];       // Write Blue to Index 0
                        dstValues[dstIndex + 1] = lookup.G[p];   // Write Green to Index 1
                        dstValues[dstIndex + 2] = lookup.R[p];   // Write Red to Index 2
                        dstValues[dstIndex + 3] = a;                         // Write Alpha to Index 3, Maintaining Input
                    }
                }

                System.Runtime.InteropServices.Marshal.Copy(dstValues, 0, dstData.Data, dstValues.Length);
            }

            return result;
        }

        public static int[,] GenerateBayerMatrix(int dimension)
        {
            int[,] matrix = new int[,] { { 0, 2 }, { 3, 1 } };
            int currentDim = 2;

            while (currentDim < dimension)
            {
                int newDim = currentDim * 2;
                int[,] newMatrix = new int[newDim, newDim];
                for (int y = 0; y < currentDim; y++)
                {
                    for (int x = 0; x < currentDim; x++)
                    {
                        int val = matrix[y, x] * 4;
                        newMatrix[y, x] = val;
                        newMatrix[y, x + currentDim] = val + 2;
                        newMatrix[y + currentDim, x] = val + 3;
                        newMatrix[y + currentDim, x + currentDim] = val + 1;
                    }
                }
                matrix = newMatrix;
                currentDim = newDim;
            }
            return matrix;
        }
    }
}
