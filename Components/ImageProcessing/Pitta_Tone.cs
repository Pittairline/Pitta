using System;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;

namespace Pitta
{
    /// <summary>
    /// Tone adjustments before dithering: levels, gamma, contrast and brightness, sharpening and grain.
    /// Grain and sharpening work at this component's resolution, so for a gritty lo-fi look scale the
    /// image down here and dither at Scale 1; otherwise a later downscale averages them away.
    /// </summary>
    public class Pitta_Tone : ImageOutputComponent
    {
        public Pitta_Tone()
          : base("Tone", "Tone",
              "Adjusts the tones of an image before dithering: levels, gamma, contrast, brightness, sharpening and grain. Grain and sharpening work at this component's resolution: scale down here and dither at Scale 1 to keep them visible.",
              "Pitta", "Image Processing")
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Bitmap", "Bmp", "The image to adjust (Eto or System.Drawing bitmap)", GH_ParamAccess.item); // 0
            pManager.AddNumberParameter("Scale", "Sc", "Image scale before adjusting: 1.0 = original, 0.25 = a quarter. Scale down here for visible grain, then dither at Scale 1", GH_ParamAccess.item, 1.0); // 1
            pManager.AddNumberParameter("Black Point", "Blk", "Input level that becomes black, 0 to 1. Raise it to crush the shadows", GH_ParamAccess.item, 0.0); // 2
            pManager.AddNumberParameter("White Point", "Wht", "Input level that becomes white, 0 to 1. Lower it to blow out the highlights", GH_ParamAccess.item, 1.0); // 3
            pManager.AddNumberParameter("Gamma", "Gam", "Mid-tone curve: above 1 brightens, below 1 darkens the mid tones", GH_ParamAccess.item, 1.0); // 4
            pManager.AddNumberParameter("Contrast", "Con", "-1 to 1: below 0 flattens, above 0 pushes tones apart", GH_ParamAccess.item, 0.0); // 5
            pManager.AddNumberParameter("Brightness", "Bri", "-1 to 1: shifts all tones darker or lighter", GH_ParamAccess.item, 0.0); // 6
            pManager.AddNumberParameter("Sharpen", "Shp", "0 to 3: edge sharpening (unsharp mask), for crisp, harsh outlines", GH_ParamAccess.item, 0.0); // 7
            pManager.AddNumberParameter("Grain", "Grn", "0 to 1: amount of noise, for a rough, photocopied texture", GH_ParamAccess.item, 0.0); // 8
            pManager.AddIntegerParameter("Seed", "Sd", "Random seed for the grain; the same seed gives the same grain", GH_ParamAccess.item, 1); // 9
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The adjusted image." + ImageOutputNote, GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            GH_ObjectWrapper wrapper = null;
            double scale = 1.0, black = 0.0, white = 1.0, gamma = 1.0, contrast = 0.0, brightness = 0.0, sharpen = 0.0, grain = 0.0;
            int seed = 1;

            if (!DA.GetData(0, ref wrapper)) return;
            DA.GetData(1, ref scale);
            DA.GetData(2, ref black);
            DA.GetData(3, ref white);
            DA.GetData(4, ref gamma);
            DA.GetData(5, ref contrast);
            DA.GetData(6, ref brightness);
            DA.GetData(7, ref sharpen);
            DA.GetData(8, ref grain);
            DA.GetData(9, ref seed);

            if (white <= black)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "White Point must be greater than Black Point.");
                return;
            }
            if (gamma <= 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Gamma must be greater than 0.");
                return;
            }

            Eto.Drawing.Bitmap input = ImagePipelineUtils.ExtractEtoBitmap(wrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (input == null) return;

            var settings = new ToneSettings
            {
                BlackPoint = Clamp(black, 0, 1),
                WhitePoint = Clamp(white, 0, 1),
                Gamma = gamma,
                Contrast = Clamp(contrast, -1, 1),
                Brightness = Clamp(brightness, -1, 1),
                Sharpen = Clamp(sharpen, 0, 3),
                Grain = Clamp(grain, 0, 1),
                Seed = seed,
            };

            using (Eto.Drawing.Bitmap scaled = ImagePipelineUtils.ScaleBitmap(input, Math.Max(0.01, scale)))
            {
                SetImageOutput(DA, 0, ToneAdjust.Apply(scaled, settings));
            }
        }

        private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("Tone");

        public override Guid ComponentGuid => new Guid("D2F6A847-3B1C-4E09-8A75-C61E94B2D03F");
    }

    internal sealed class ToneSettings
    {
        public double BlackPoint;
        public double WhitePoint = 1;
        public double Gamma = 1;
        public double Contrast;
        public double Brightness;
        public double Sharpen;
        public double Grain;
        public int Seed = 1;
    }

    /// <summary>The tone pipeline: levels, gamma, contrast/brightness (as one lookup table), then sharpen, then grain.</summary>
    internal static class ToneAdjust
    {
        public static Eto.Drawing.Bitmap Apply(Eto.Drawing.Bitmap bmp, ToneSettings s)
        {
            byte[] lut = BuildLookupTable(s);
            int w = bmp.Width, h = bmp.Height;
            var result = new Eto.Drawing.Bitmap(w, h, Eto.Drawing.PixelFormat.Format32bppRgba);

            using (var srcData = bmp.Lock())
            using (var dstData = result.Lock())
            {
                ImagePipelineUtils.EnsureFourBytesPerPixel(srcData);
                ImagePipelineUtils.EnsureFourBytesPerPixel(dstData);
                int srcStride = srcData.ScanWidth, dstStride = dstData.ScanWidth;
                byte[] src = new byte[srcStride * h];
                System.Runtime.InteropServices.Marshal.Copy(srcData.Data, src, 0, src.Length);

                // 1. Levels, gamma, contrast and brightness: one lookup per channel
                byte[] toned = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int si = (y * srcStride) + (x * 4), ti = ((y * w) + x) * 4;
                        toned[ti] = lut[src[si]];
                        toned[ti + 1] = lut[src[si + 1]];
                        toned[ti + 2] = lut[src[si + 2]];
                        toned[ti + 3] = src[si + 3];
                    }

                // 2. Sharpen: unsharp mask against a 3x3 box blur
                byte[] sharpened = s.Sharpen > 0 ? Sharpen(toned, w, h, s.Sharpen) : toned;

                // 3. Grain: deterministic monochrome noise
                byte[] dst = new byte[dstStride * h];
                double amplitude = s.Grain * 160.0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int ti = ((y * w) + x) * 4, di = (y * dstStride) + (x * 4);
                        int noise = amplitude > 0 ? (int)Math.Round((Hash(x, y, s.Seed) - 0.5) * 2 * amplitude) : 0;
                        dst[di] = (byte)ImagePipelineUtils.Clamp(sharpened[ti] + noise);
                        dst[di + 1] = (byte)ImagePipelineUtils.Clamp(sharpened[ti + 1] + noise);
                        dst[di + 2] = (byte)ImagePipelineUtils.Clamp(sharpened[ti + 2] + noise);
                        dst[di + 3] = sharpened[ti + 3];
                    }
                System.Runtime.InteropServices.Marshal.Copy(dst, 0, dstData.Data, dst.Length);
            }
            return result;
        }

        private static byte[] BuildLookupTable(ToneSettings s)
        {
            var lut = new byte[256];
            double range = Math.Max(1e-6, s.WhitePoint - s.BlackPoint);
            // Contrast factor from -1..1 (0 = unchanged); approaches a hard threshold near 1
            double c = s.Contrast * 255.0 * 0.99;
            double factor = (259.0 * (c + 255.0)) / (255.0 * (259.0 - c));
            for (int i = 0; i < 256; i++)
            {
                double v = ((i / 255.0) - s.BlackPoint) / range;            // levels
                v = Math.Max(0, Math.Min(1, v));
                v = Math.Pow(v, 1.0 / s.Gamma);                              // gamma
                v = (factor * ((v * 255.0) - 128.0)) + 128.0;                // contrast
                v += s.Brightness * 255.0;                                   // brightness
                lut[i] = (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
            }
            return lut;
        }

        private static byte[] Sharpen(byte[] img, int w, int h, double amount)
        {
            var output = new byte[img.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = ((y * w) + x) * 4;
                    for (int c = 0; c < 3; c++)
                    {
                        int sum = 0, count = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int yy = y + dy;
                            if (yy < 0 || yy >= h) continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx;
                                if (xx < 0 || xx >= w) continue;
                                sum += img[(((yy * w) + xx) * 4) + c];
                                count++;
                            }
                        }
                        double blur = (double)sum / count;
                        output[i + c] = (byte)ImagePipelineUtils.Clamp((int)Math.Round(img[i + c] + (amount * (img[i + c] - blur))));
                    }
                    output[i + 3] = img[i + 3];
                }
            return output;
        }

        private static double Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393) ^ (uint)(y * 668265263) ^ (uint)(seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216.0;
            }
        }
    }
}
