using System;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;

namespace Pitta
{
    /// <summary>How the layer is combined with the base image.</summary>
    public enum BlendMode
    {
        Normal = 0,
        Multiply = 1,
        Screen = 2,
        Overlay = 3,
        Darken = 4,
        Lighten = 5,
        Difference = 6,
        Add = 7,
    }

    /// <summary>
    /// Combines two images: e.g. a capture multiplied with Extract Viewport's line pass for
    /// cartoon-style outlines, or mixed through the depth pass as a mask.
    /// </summary>
    public class Pitta_Composite : ImageOutputComponent
    {
        public Pitta_Composite()
          : base("Composite", "Comp",
              "Combines a layer with a base image: Normal, Multiply, Screen, Overlay, Darken, Lighten, Difference or Add, optionally through a mask. " +
              "Multiply Extract Viewport's line pass onto the capture for cartoon-style outlines, or use the depth pass as a mask.",
              "Pitta", "Image Processing")
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Base", "A", "The base image; the result has its size", GH_ParamAccess.item); // 0
            pManager.AddGenericParameter("Layer", "B", "The image combined onto the base; resized to the base if needed. Its transparency is respected", GH_ParamAccess.item); // 1
            pManager.AddIntegerParameter("Mode", "M",
                "0 Normal, 1 Multiply (darkens: lines on white keep only the lines), 2 Screen (lightens), 3 Overlay (contrast), 4 Darken, 5 Lighten, 6 Difference, 7 Add",
                GH_ParamAccess.item, (int)BlendMode.Multiply); // 2
            pManager.AddNumberParameter("Amount", "Amt", "0 to 1: how strongly the layer is applied", GH_ParamAccess.item, 1.0); // 3
            pManager.AddGenericParameter("Mask", "Msk",
                "Optional: an image whose brightness sets where the layer is applied (white = fully, black = not at all), e.g. the depth pass", GH_ParamAccess.item); // 4
            pManager.AddBooleanParameter("Invert Mask", "Inv", "Swaps white and black of the mask", GH_ParamAccess.item, false); // 5
            pManager[4].Optional = true;

            if (pManager[2] is Param_Integer mode)
                foreach (BlendMode m in Enum.GetValues(typeof(BlendMode)))
                    mode.AddNamedValue(m.ToString(), (int)m);
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The combined image." + ImageOutputNote, GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            GH_ObjectWrapper baseWrapper = null, layerWrapper = null, maskWrapper = null;
            int mode = (int)BlendMode.Multiply;
            double amount = 1.0;
            bool invert = false;

            if (!DA.GetData(0, ref baseWrapper)) return;
            if (!DA.GetData(1, ref layerWrapper)) return;
            DA.GetData(2, ref mode);
            DA.GetData(3, ref amount);
            bool masked = DA.GetData(4, ref maskWrapper);
            DA.GetData(5, ref invert);

            if (!Enum.IsDefined(typeof(BlendMode), mode))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Mode must be a number from 0 to 7.");
                return;
            }

            void Warn(string msg) => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg);
            Eto.Drawing.Bitmap a = ImagePipelineUtils.ExtractEtoBitmap(baseWrapper, Warn);
            Eto.Drawing.Bitmap b = ImagePipelineUtils.ExtractEtoBitmap(layerWrapper, Warn);
            Eto.Drawing.Bitmap m = masked ? ImagePipelineUtils.ExtractEtoBitmap(maskWrapper, Warn) : null;
            if (a == null || b == null) return;

            int w = a.Width, h = a.Height;
            ImageBuffer baseImage = ImageBuffer.Read(a, w, h, smooth: true);
            ImageBuffer layer = ImageBuffer.Read(b, w, h, smooth: true);
            ImageBuffer mask = m != null ? ImageBuffer.Read(m, w, h, smooth: true) : null;

            SetImageOutput(DA, 0, ImageComposite.Apply(baseImage, layer, (BlendMode)mode, Math.Max(0, Math.Min(1, amount)), mask, invert).ToBitmap());
        }

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("Composite");

        public override Guid ComponentGuid => new Guid("7B3E5D19-C2A4-4F8B-9E61-0D45A8C3F217");
    }

    /// <summary>The blending maths, per channel on 0-255 values.</summary>
    internal static class ImageComposite
    {
        public static ImageBuffer Apply(ImageBuffer a, ImageBuffer b, BlendMode mode, double amount, ImageBuffer mask, bool invertMask)
        {
            byte[] table = BlendTable(mode);
            var result = new ImageBuffer(a.Width, a.Height);
            byte[] pa = a.Pixels, pb = b.Pixels, dst = result.Pixels;

            for (int i = 0; i < pa.Length; i += 4)
            {
                // How much of the blend applies here: amount, the layer's own alpha and the mask
                double f = amount * (pb[i + 3] / 255.0);
                if (mask != null)
                {
                    int l = mask.Luminance(i);
                    f *= (invertMask ? 255 - l : l) / 255.0;
                }

                for (int c = 0; c < 3; c++)
                {
                    int under = pa[i + c];
                    int blended = table[(under << 8) | pb[i + c]];
                    dst[i + c] = (byte)(under + (int)Math.Round((blended - under) * f));
                }
                dst[i + 3] = pa[i + 3];
            }
            return result;
        }

        /// <summary>All 256 × 256 results of a mode, indexed by (base &lt;&lt; 8) | layer.</summary>
        private static byte[] BlendTable(BlendMode mode)
        {
            var table = new byte[256 * 256];
            for (int a = 0; a < 256; a++)
                for (int b = 0; b < 256; b++)
                    table[(a << 8) | b] = (byte)Math.Max(0, Math.Min(255, Math.Round(Blend(mode, a / 255.0, b / 255.0) * 255.0)));
            return table;
        }

        private static double Blend(BlendMode mode, double a, double b)
        {
            switch (mode)
            {
                case BlendMode.Multiply: return a * b;
                case BlendMode.Screen: return 1 - ((1 - a) * (1 - b));
                case BlendMode.Overlay: return a < 0.5 ? 2 * a * b : 1 - (2 * (1 - a) * (1 - b));
                case BlendMode.Darken: return Math.Min(a, b);
                case BlendMode.Lighten: return Math.Max(a, b);
                case BlendMode.Difference: return Math.Abs(a - b);
                case BlendMode.Add: return Math.Min(1, a + b);
                default: return b;
            }
        }
    }
}
