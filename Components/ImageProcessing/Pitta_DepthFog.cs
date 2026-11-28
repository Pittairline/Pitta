using System;
using System.Drawing;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;

namespace Pitta
{
    /// <summary>
    /// Fades an image towards a fog colour with distance, using Extract Viewport's depth pass
    /// (near is light, far is dark, empty background black). Far parts then dither sparser.
    /// </summary>
    public class Pitta_DepthFog : ImageOutputComponent
    {
        public Pitta_DepthFog()
          : base("Depth Fog", "Fog",
              "Fades an image towards a fog colour with distance, using the depth pass of Extract Viewport. " +
              "Use the look's background colour to let far objects dissolve into it; far parts then dither sparser.",
              "Pitta", "Image Processing")
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The image to fog", GH_ParamAccess.item); // 0
            pManager.AddGenericParameter("Depth", "Dpt",
                "The depth pass of Extract Viewport: near is light, far is dark, the empty background black. Resized to the image if needed", GH_ParamAccess.item); // 1
            pManager.AddColourParameter("Colour", "Col", "The fog colour. The look's background colour makes far objects dissolve into it", GH_ParamAccess.item, Color.White); // 2
            pManager.AddNumberParameter("Start", "S",
                "Distance where the fog begins: 0 = nearest visible point, 1 = farthest. A Start greater than End fogs the near parts instead", GH_ParamAccess.item, 0.0); // 3
            pManager.AddNumberParameter("End", "E", "Distance where the fog reaches full density, 0 to 1", GH_ParamAccess.item, 1.0); // 4
            pManager.AddNumberParameter("Density", "D", "0 to 1: the strongest fog, reached at End", GH_ParamAccess.item, 1.0); // 5
            pManager.AddNumberParameter("Curve", "C", "Shapes the fade between Start and End: 1 is even, above 1 keeps more of the scene clear, below 1 thickens the fog early", GH_ParamAccess.item, 1.0); // 6
            pManager.AddBooleanParameter("Background", "BG", "Also fog the empty background (it counts as farthest)", GH_ParamAccess.item, true); // 7
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The fogged image." + ImageOutputNote, GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            GH_ObjectWrapper imageWrapper = null, depthWrapper = null;
            Color colour = Color.White;
            double start = 0.0, end = 1.0, density = 1.0, curve = 1.0;
            bool background = true;

            if (!DA.GetData(0, ref imageWrapper)) return;
            if (!DA.GetData(1, ref depthWrapper)) return;
            DA.GetData(2, ref colour);
            DA.GetData(3, ref start);
            DA.GetData(4, ref end);
            DA.GetData(5, ref density);
            DA.GetData(6, ref curve);
            DA.GetData(7, ref background);

            if (curve <= 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Curve must be greater than 0.");
                return;
            }

            void Warn(string msg) => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg);
            Eto.Drawing.Bitmap image = ImagePipelineUtils.ExtractEtoBitmap(imageWrapper, Warn);
            Eto.Drawing.Bitmap depth = ImagePipelineUtils.ExtractEtoBitmap(depthWrapper, Warn);
            if (image == null || depth == null) return;

            int w = image.Width, h = image.Height;
            ImageBuffer picture = ImageBuffer.Read(image, w, h, smooth: true);
            // Nearest neighbour: blending would turn object edges against the background into fake distances
            ImageBuffer distance = ImageBuffer.Read(depth, w, h, smooth: false);

            var settings = new FogSettings
            {
                Colour = colour,
                Start = start,
                End = end,
                Density = Math.Max(0, Math.Min(1, density)),
                Curve = curve,
                Background = background,
            };
            SetImageOutput(DA, 0, DepthFog.Apply(picture, distance, settings).ToBitmap());
        }

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("DepthFog");

        public override Guid ComponentGuid => new Guid("C4A1F863-5E2D-4B7A-8D09-31F6B2E7A5C4");
    }

    internal sealed class FogSettings
    {
        public Color Colour = Color.White;
        public double Start;
        public double End = 1;
        public double Density = 1;
        public double Curve = 1;
        public bool Background = true;
    }

    internal static class DepthFog
    {
        public static ImageBuffer Apply(ImageBuffer image, ImageBuffer depth, FogSettings s)
        {
            double[] fog = FogByDepth(s);
            var result = new ImageBuffer(image.Width, image.Height);
            byte[] src = image.Pixels, dst = result.Pixels;
            int fb = s.Colour.B, fg = s.Colour.G, fr = s.Colour.R;

            for (int i = 0; i < src.Length; i += 4)
            {
                double f = fog[depth.Luminance(i)];
                dst[i] = (byte)(src[i] + (int)Math.Round((fb - src[i]) * f));
                dst[i + 1] = (byte)(src[i + 1] + (int)Math.Round((fg - src[i + 1]) * f));
                dst[i + 2] = (byte)(src[i + 2] + (int)Math.Round((fr - src[i + 2]) * f));
                dst[i + 3] = src[i + 3];
            }
            return result;
        }

        /// <summary>Fog amount for each depth-pass value: 255 is nearest, 1 farthest, 0 the empty background.</summary>
        private static double[] FogByDepth(FogSettings s)
        {
            var fog = new double[256];
            for (int value = 0; value < 256; value++)
            {
                if (value == 0 && !s.Background) continue;
                double d = 1.0 - (value / 255.0);   // 0 = near, 1 = far; the background counts as farthest
                double t;
                if (Math.Abs(s.End - s.Start) < 1e-9)
                    t = (s.End >= s.Start ? d >= s.Start : d <= s.Start) ? 1 : 0;
                else
                    t = Math.Max(0, Math.Min(1, (d - s.Start) / (s.End - s.Start)));
                fog[value] = Math.Pow(t, s.Curve) * s.Density;
            }
            return fog;
        }
    }
}
