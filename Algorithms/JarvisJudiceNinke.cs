using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Pitta.Algorithms
{
    public static class JarvisJudiceNinke
    {
        
        public static void AddError(float[] bufferR, float[] bufferG, float[] bufferB, int w, int h, int nx, int ny, float errR, float errG, float errB, float weight)
        {
            int idx = ny * w + nx;
            bufferR[idx] += errR * weight;
            bufferG[idx] += errG * weight;
            bufferB[idx] += errB * weight;
        }
        public static Eto.Drawing.Bitmap ProcessJJNDitheringEto(Eto.Drawing.Bitmap bmp, List<Eto.Drawing.Color> palette)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            Eto.Drawing.Bitmap result = new Eto.Drawing.Bitmap(w, h, Eto.Drawing.PixelFormat.Format32bppRgba);

            // Lock pixels for high-speed writing
            using (var srcData = bmp.Lock())
            using (var dstData = result.Lock())
            {
                int srcStride = srcData.ScanWidth;
                int dstStride = dstData.ScanWidth;

                int bytes = srcStride * h;
                byte[] srcValues = new byte[bytes];
                byte[] dstValues = new byte[bytes];

                System.Runtime.InteropServices.Marshal.Copy(srcData.Data, srcValues, 0, bytes);

                // Use float arrays to accumulate error over the image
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

                        Eto.Drawing.Color nearest = ImagePipelineUtils.GetNearestColorEto(r, g, b, palette);

                        int newR = (int)(nearest.R * 255);
                        int newG = (int)(nearest.G * 255);
                        int newB = (int)(nearest.B * 255);

                        float errR = r - newR;
                        float errG = g - newG;
                        float errB = b - newB;

                        int index = (y * srcStride) + (x * 4);
                        dstValues[index] = (byte)newB;
                        dstValues[index + 1] = (byte)newG;
                        dstValues[index + 2] = (byte)newR;
                        dstValues[index + 3] = srcValues[index + 3]; // Maintain Alpha

                        // Distribute error for Jarvis, Judice, and Ninke
                        //          X   7   5
                        //  3   5   7   5   3
                        //  1   3   5   3   1
                        //  (divided by 48)

                        // y
                        if (x + 1 < w) AddError(bufferR, bufferG, bufferB, w, h, x + 1, y, errR, errG, errB, 7.0f / 48.0f);
                        if (x + 2 < w) AddError(bufferR, bufferG, bufferB, w, h, x + 2, y, errR, errG, errB, 5.0f / 48.0f);

                        // y + 1
                        if (y + 1 < h)
                        {
                            if (x - 2 >= 0) AddError(bufferR, bufferG, bufferB, w, h, x - 2, y + 1, errR, errG, errB, 3.0f / 48.0f);
                            if (x - 1 >= 0) AddError(bufferR, bufferG, bufferB, w, h, x - 1, y + 1, errR, errG, errB, 5.0f / 48.0f);
                            AddError(bufferR, bufferG, bufferB, w, h, x, y + 1, errR, errG, errB, 7.0f / 48.0f);
                            if (x + 1 < w) AddError(bufferR, bufferG, bufferB, w, h, x + 1, y + 1, errR, errG, errB, 5.0f / 48.0f);
                            if (x + 2 < w) AddError(bufferR, bufferG, bufferB, w, h, x + 2, y + 1, errR, errG, errB, 3.0f / 48.0f);
                        }

                        // y + 2
                        if (y + 2 < h)
                        {
                            if (x - 2 >= 0) AddError(bufferR, bufferG, bufferB, w, h, x - 2, y + 2, errR, errG, errB, 1.0f / 48.0f);
                            if (x - 1 >= 0) AddError(bufferR, bufferG, bufferB, w, h, x - 1, y + 2, errR, errG, errB, 3.0f / 48.0f);
                            AddError(bufferR, bufferG, bufferB, w, h, x, y + 2, errR, errG, errB, 5.0f / 48.0f);
                            if (x + 1 < w) AddError(bufferR, bufferG, bufferB, w, h, x + 1, y + 2, errR, errG, errB, 3.0f / 48.0f);
                            if (x + 2 < w) AddError(bufferR, bufferG, bufferB, w, h, x + 2, y + 2, errR, errG, errB, 1.0f / 48.0f);
                        }
                    }
                }

                System.Runtime.InteropServices.Marshal.Copy(dstValues, 0, dstData.Data, bytes);
            }

            return result;
        }
    }
}
