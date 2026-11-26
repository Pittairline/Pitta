using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Pitta.Algorithms;
using Pitta.Properties;
using Rhino.Geometry;
using Rhino.UI;
using System;
using System.Collections.Generic;

namespace Pitta
{
    public class Pitta_Bayer_Dither : GH_Component
    {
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
            pManager.AddBooleanParameter("Run", "Run", "Boolean Input to run the image processing", GH_ParamAccess.item); // 0
            pManager.AddGenericParameter("Bitmap", "Bmp", "The image that the dithering should run on", GH_ParamAccess.item); // 1
            pManager.AddIntegerParameter("Level", "ByL", "The Size of the Bayer Grid cell to be used", GH_ParamAccess.item, 2); // 2
            pManager.AddColourParameter("Palette", "Plt", "The colour palette, if omitted - black/white will be used", GH_ParamAccess.list); // 3
            pManager.AddNumberParameter("Scale", "Sc", "Double for image scaling, 0.1 = 10% of original Bitmap Resolution", GH_ParamAccess.item, 0.1); // 4

        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Eto_Bitmap", "Image (Eto)", "The rendered Dithering image in Rhinos Eto Format", GH_ParamAccess.item); // 0
            pManager.AddGenericParameter("Sys_Bitmap", "Image (System)", "The rendered Dithering image in System Format", GH_ParamAccess.item); // 1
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
            double scale = 1.0;

            if (!DA.GetData(0, ref run) || !run) return;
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
            bayerLevel = Math.Max(1, bayerLevel);
            int bayerDim = (int)Math.Pow(2, bayerLevel);

            List<Eto.Drawing.Color> palette = ImagePipelineUtils.ValidatePalette(sysPalette);
            Eto.Drawing.Bitmap scaledBmp = ImagePipelineUtils.ScaleBitmap(inputBmp, scale);

            // 3. Execute Component-Specific Algorithm

            Eto.Drawing.Bitmap ditheredEtoBmp = Bayer.ProcessBayerDitheringEto(scaledBmp, bayerDim, palette);
            // 4. Final Conversions & Outputs

            System.Drawing.Bitmap ditheredSysBmp = ImagePipelineUtils.ConvertToSystemBitmap(ditheredEtoBmp);

            DA.SetData(0, ditheredEtoBmp); // Output native Eto
            DA.SetData(1, ditheredSysBmp); // Output standard System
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