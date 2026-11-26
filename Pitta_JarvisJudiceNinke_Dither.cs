using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Pitta.Algorithms;
using Rhino.Geometry;
using Rhino.UI;
using System;
using System.Collections.Generic;

namespace Pitta
{
    public class Pitta_JarvisJudiceNinke_Dither : GH_Component
    {
        public Pitta_JarvisJudiceNinke_Dither()
          : base("Jarvis Judice Ninke Dithering", "JJNDither",
              "Apply a Jarvis, Judice, and Ninke Dithering algorithm to a bitmap",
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
            pManager.AddColourParameter("Palette", "Plt", "The colour palette, if omitted - black/white will be used", GH_ParamAccess.list); // 2
            pManager.AddNumberParameter("Scale", "Sc", "Double for image scaling, 0.1 = 10% of original Bitmap Resolution", GH_ParamAccess.item); // 3
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Eto_Bitmap", "Image (Eto)", "The rendered Dithering image in Rhinos Eto Format", GH_ParamAccess.item); // 0
            pManager.AddGenericParameter("Sys_Bitmap", "Image (System)", "The rendered Dithering image in System Format", GH_ParamAccess.item);// 1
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
            double scale = 1.0;

            if (!DA.GetData(0, ref run) || !run) return;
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
            Eto.Drawing.Bitmap scaledBmp = ImagePipelineUtils.ScaleBitmap(inputBmp, scale);

            // 3. Execute Component-Specific Algorithm

            Eto.Drawing.Bitmap ditheredEtoBmp = JarvisJudiceNinke.ProcessJJNDitheringEto(scaledBmp, palette);
            // 4. Final Conversions & Outputs

            System.Drawing.Bitmap ditheredSysBmp = ImagePipelineUtils.ConvertToSystemBitmap(ditheredEtoBmp);

            DA.SetData(0, ditheredEtoBmp); // Output native Eto
            DA.SetData(1, ditheredSysBmp); // Output standard System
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
            get { return new Guid("111C6B4E-1AB1-4EEB-9E32-DF3CBEF3EAB4"); } // Generated a random GUID
        }
    }
}
