using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using System;
using System.Collections.Generic;

namespace Pitta
{
    public class Pitta_Atkinson_Dither : ImageOutputComponent
    {
        public Pitta_Atkinson_Dither()
          : base("Atkinson Dithering", "ADither",
              "Apply an Atkinson Dithering algorithm to a bitmap",
              "Pitta", "Dithering")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Set to true to run the image processing", GH_ParamAccess.item, false); // 0
            pManager.AddGenericParameter("Bitmap", "Bmp", "The image that the dithering should run on (Eto or System.Drawing bitmap)", GH_ParamAccess.item); // 1
            pManager.AddColourParameter("Palette", "Plt", "The colour palette. If omitted, black and white is used", GH_ParamAccess.list); // 2
            pManager.AddNumberParameter("Scale", "Sc", "Image scale before dithering: 0.1 = 10% of the original resolution, 1.0 = original", GH_ParamAccess.item, 0.1); // 3

            pManager[2].Optional = true;
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The dithered image." + ImageOutputNote, GH_ParamAccess.item); // 0
        }

        private int Clamp(int value)
        {
            if (value < 0) return 0;
            if (value > 255) return 255;
            return value;
        }

        private Eto.Drawing.Bitmap ProcessAtkinsonDitheringEto(Eto.Drawing.Bitmap bmp, List<Eto.Drawing.Color> palette)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            Eto.Drawing.Bitmap result = new Eto.Drawing.Bitmap(w, h, Eto.Drawing.PixelFormat.Format32bppRgba);

            // Lock pixels for high-speed writing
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
                        int r = Clamp((int)Math.Round(bufferR[bufIdx]));
                        int g = Clamp((int)Math.Round(bufferG[bufIdx]));
                        int b = Clamp((int)Math.Round(bufferB[bufIdx]));

                        Eto.Drawing.Color nearest = ImagePipelineUtils.GetNearestColorEto(r, g, b, palette);

                        int newR = (int)(nearest.R * 255);
                        int newG = (int)(nearest.G * 255);
                        int newB = (int)(nearest.B * 255);

                        float errR = r - newR;
                        float errG = g - newG;
                        float errB = b - newB;

                        int index = (y * srcStride) + (x * 4);
                        int dstIndex = (y * dstStride) + (x * 4);
                        dstValues[dstIndex] = (byte)newB;
                        dstValues[dstIndex + 1] = (byte)newG;
                        dstValues[dstIndex + 2] = (byte)newR;
                        dstValues[dstIndex + 3] = srcValues[index + 3]; // Maintain Alpha

                        // Distribute error for Atkinson
                        float errR8 = errR / 8.0f;
                        float errG8 = errG / 8.0f;
                        float errB8 = errB / 8.0f;

                        if (x + 1 < w)
                        {
                            bufferR[y * w + (x + 1)] += errR8;
                            bufferG[y * w + (x + 1)] += errG8;
                            bufferB[y * w + (x + 1)] += errB8;
                        }
                        
                        if (x + 2 < w)
                        {
                            bufferR[y * w + (x + 2)] += errR8;
                            bufferG[y * w + (x + 2)] += errG8;
                            bufferB[y * w + (x + 2)] += errB8;
                        }

                        if (y + 1 < h)
                        {
                            if (x - 1 >= 0)
                            {
                                bufferR[(y + 1) * w + (x - 1)] += errR8;
                                bufferG[(y + 1) * w + (x - 1)] += errG8;
                                bufferB[(y + 1) * w + (x - 1)] += errB8;
                            }

                            bufferR[(y + 1) * w + x] += errR8;
                            bufferG[(y + 1) * w + x] += errG8;
                            bufferB[(y + 1) * w + x] += errB8;

                            if (x + 1 < w)
                            {
                                bufferR[(y + 1) * w + (x + 1)] += errR8;
                                bufferG[(y + 1) * w + (x + 1)] += errG8;
                                bufferB[(y + 1) * w + (x + 1)] += errB8;
                            }
                        }

                        if (y + 2 < h)
                        {
                            bufferR[(y + 2) * w + x] += errR8;
                            bufferG[(y + 2) * w + x] += errG8;
                            bufferB[(y + 2) * w + x] += errB8;
                        }
                    }
                }

                System.Runtime.InteropServices.Marshal.Copy(dstValues, 0, dstData.Data, dstValues.Length);
            }

            return result;
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            // --- 1. Gather Inputs ---
            bool run = false;
            GH_ObjectWrapper imageWrapper = null;
            List<System.Drawing.Color> sysPalette = new List<System.Drawing.Color>();
            double scale = 0.1;

            DA.GetData(0, ref run);
            if (!run)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Set Run to true to process the image.");
                return;
            }
            if (!DA.GetData(1, ref imageWrapper)) return;
            DA.GetDataList(2, sysPalette);
            DA.GetData(3, ref scale);

            // 2. Pass through the Image Pipeline

            // Extract Image
            Eto.Drawing.Bitmap inputBmp = ImagePipelineUtils.ExtractEtoBitmap(imageWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (inputBmp == null) return;

            // Validate variables
            scale = Math.Max(0.01, scale);

            List<Eto.Drawing.Color> palette = ImagePipelineUtils.ValidatePalette(sysPalette);

            // 3. Execute Component-Specific Algorithm
            Eto.Drawing.Bitmap ditheredEtoBmp;
            using (Eto.Drawing.Bitmap scaledBmp = ImagePipelineUtils.ScaleBitmap(inputBmp, scale))
            {
                ditheredEtoBmp = ProcessAtkinsonDitheringEto(scaledBmp, palette);
            }

            // 4. Output (Eto by default, System.Drawing via the right-click menu)
            SetImageOutput(DA, 0, ditheredEtoBmp);
        }

        /// <summary>
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon
        {
            get
            {
                return null;
            }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("B5D14298-639D-460B-883F-311D7BBFA590"); }
        }
    }
}
