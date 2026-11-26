using System;
using System.Collections.Generic;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_ImageStats : GH_Component
    {
        /// <summary>
        /// Initializes a new instance of the Pitta_ImageStats class.
        /// </summary>
        public Pitta_ImageStats()
          : base("Pitta_ImageStats", "ImgStats",
              "Outputs the statistics of a given image, including dimensions, total pixels, and aspect ratio.",
              "Pitta", "Utility")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Bitmap", "Bitmap", "The Eto or System Bitmap to analyze", GH_ParamAccess.item);
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddIntegerParameter("Width", "W", "Image width in pixels", GH_ParamAccess.item);
            pManager.AddIntegerParameter("Height", "H", "Image height in pixels", GH_ParamAccess.item);
            pManager.AddIntegerParameter("Total Pixels", "TP", "Total number of pixels", GH_ParamAccess.item);
            pManager.AddNumberParameter("Aspect Ratio", "AR", "Image aspect ratio (Width / Height)", GH_ParamAccess.item);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            GH_ObjectWrapper bitmapWrapper = null;
            if (!DA.GetData(0, ref bitmapWrapper)) return;

            // Safely extract the image strictly as an Eto Bitmap for cross-platform compatibility
            var etoBmp = ImagePipelineUtils.ExtractEtoBitmap(bitmapWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));

            if (etoBmp != null)
            {
                int width = etoBmp.Width;
                int height = etoBmp.Height;
                int totalPixels = width * height;
                double aspectRatio = height > 0 ? (double)width / height : 0;

                DA.SetData(0, width);
                DA.SetData(1, height);
                DA.SetData(2, totalPixels);
                DA.SetData(3, aspectRatio);
            }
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
                return null;
            }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("0974DB3C-EA48-4D66-B06F-EDF33618C713"); }
        }
    }
}