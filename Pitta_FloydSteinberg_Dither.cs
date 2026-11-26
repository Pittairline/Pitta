using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Pitta.Algorithms;
using System;
using System.Collections.Generic;

namespace Pitta
{
    public class Pitta_FloydSteinberg_Dither : ImageOutputComponent
    {
        public Pitta_FloydSteinberg_Dither()
          : base("Floyd Steinberg Dithering", "FSDither",
              "Apply a Floyd Steinberg Dithering algorithm to a bitmap",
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
                ditheredEtoBmp = ErrorDiffusion.Process(scaledBmp, palette, DiffusionKernel.FloydSteinberg);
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
                //You can add image files to your project resources and access them like this:
                // return Resources.IconForThisComponent;
                //    return Resources.FloydSteinberg24x24;
                return null;
            }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("E64CFFBB-94E7-4CB2-A7C8-6C89F355BE80"); }
        }
    }
}
