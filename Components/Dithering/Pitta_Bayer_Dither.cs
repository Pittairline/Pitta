using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using Pitta.Algorithms;
using System;
using System.Collections.Generic;

namespace Pitta
{
    public class Pitta_Bayer_Dither : ImageOutputComponent
    {
        // Level 6 = 64x64 threshold matrix; larger matrices add nothing visible and grow quickly in memory.
        private const int MaxBayerLevel = 6;

        /// <summary>
        /// Each implementation of GH_Component must provide a public 
        /// constructor without any arguments.
        /// Category represents the Tab in which the component will appear, 
        /// Subcategory the panel. If you use non-existing tab or panel names, 
        /// new tabs/panels will automatically be created.
        /// </summary>
        public Pitta_Bayer_Dither()
          : base("Bayer Dithering", "BayerDither",
            "Apply a Bayer Dithering algorithm to a bitmap",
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
            pManager.AddIntegerParameter("Level", "ByL", "Size of the Bayer threshold matrix: 1 = 2x2, 2 = 4x4, 3 = 8x8, 4 = 16x16 (max 6). Right-click for presets", GH_ParamAccess.item, 2); // 2
            pManager.AddColourParameter("Palette", "Plt", "The colour palette. If omitted, black and white is used", GH_ParamAccess.list); // 3
            pManager.AddNumberParameter("Scale", "Sc", "Image scale before dithering: 0.1 = 10% of the original resolution, 1.0 = original", GH_ParamAccess.item, 0.1); // 4

            var level = (Param_Integer)pManager[2];
            level.AddNamedValue("2x2", 1);
            level.AddNamedValue("4x4", 2);
            level.AddNamedValue("8x8", 3);
            level.AddNamedValue("16x16", 4);

            pManager[3].Optional = true;
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The dithered image." + ImageOutputNote, GH_ParamAccess.item); // 0
        }

        //HELPER FUNCTIONS

        

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object can be used to retrieve data from input parameters and 
        /// to store data in output parameters.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            // --- 1. Gather Inputs ---
            bool run = false;
            GH_ObjectWrapper imageWrapper = null;
            int bayerLevel = 2;
            List<System.Drawing.Color> sysPalette = new List<System.Drawing.Color>();
            double scale = 0.1;

            DA.GetData(0, ref run);
            if (!run)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Set Run to true to process the image.");
                return;
            }
            if (!DA.GetData(1, ref imageWrapper)) return;
            DA.GetData(2, ref bayerLevel);
            DA.GetDataList(3, sysPalette);
            DA.GetData(4, ref scale);

            // 2. Pass through the Image Pipeline

            // Extract Image
            Eto.Drawing.Bitmap inputBmp = ImagePipelineUtils.ExtractEtoBitmap(imageWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (inputBmp == null) return;

            // Validate variables
            scale = Math.Max(0.01, scale);
            if (bayerLevel > MaxBayerLevel)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"Level was limited to {MaxBayerLevel}.");
                bayerLevel = MaxBayerLevel;
            }
            bayerLevel = Math.Max(1, bayerLevel);
            int bayerDim = 1 << bayerLevel;

            List<Eto.Drawing.Color> palette = ImagePipelineUtils.ValidatePalette(sysPalette);

            // 3. Execute Component-Specific Algorithm
            Eto.Drawing.Bitmap ditheredEtoBmp;
            using (Eto.Drawing.Bitmap scaledBmp = ImagePipelineUtils.ScaleBitmap(inputBmp, scale))
            {
                ditheredEtoBmp = Bayer.ProcessBayerDitheringEto(scaledBmp, bayerDim, palette);
            }

            // 4. Output (Eto by default, System.Drawing via the right-click menu)
            SetImageOutput(DA, 0, ditheredEtoBmp);
        }

  
        protected override System.Drawing.Bitmap Icon
        {
            get
            {
                //You can add image files to your project resources and access them like this:
                // return Resources.IconForThisComponent;
                //    return Resources.Beyer24x24;
                return null;
            }
        }

        /// <summary>
        /// Each component must have a unique Guid to identify it. 
        /// It is vital this Guid doesn't change otherwise old ghx files 
        /// that use the old ID will partially fail during loading.
        /// </summary>
        public override Guid ComponentGuid => new Guid("2c291522-8353-4457-a413-58b302db21ad");
    }
}