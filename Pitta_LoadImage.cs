using System;
using System.IO;

using Grasshopper.Kernel;

namespace Pitta
{
    public class Pitta_LoadImage : GH_Component
    {
        /// <summary>
        /// Initializes a new instance of the Pitta_LoadImage class.
        /// </summary>
        public Pitta_LoadImage()
          : base("Pitta_LoadImage", "LoadImg",
              "Loads an image from a file path and outputs it as both System and Eto Data Objects.",
              "Pitta", "Utility")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddTextParameter("File Path", "Path", "Path to the image file to load", GH_ParamAccess.item);
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("System Bitmap", "Sys", "Loaded image as System.Drawing.Bitmap", GH_ParamAccess.item);
            pManager.AddGenericParameter("Eto Bitmap", "Eto", "Loaded image as Eto.Drawing.Bitmap", GH_ParamAccess.item);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            string path = string.Empty;
            if (!DA.GetData(0, ref path)) return;

            if (!File.Exists(path))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"File does not exist: {path}");
                return;
            }

            try
            {
                // Loading System.Drawing.Bitmap without locking the file
                System.Drawing.Bitmap sysBmp = null;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
                {
                    using (var tempBmp = new System.Drawing.Bitmap(fs))
                    {
                        sysBmp = new System.Drawing.Bitmap(tempBmp);
                    }
                }

                // Loading Eto.Drawing.Bitmap natively
                Eto.Drawing.Bitmap etoBmp = new Eto.Drawing.Bitmap(path);

                DA.SetData(0, sysBmp);
                DA.SetData(1, etoBmp);
            }
            catch (Exception ex)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"Failed to load image: {ex.Message}");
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
            get { return new Guid("0E36460F-34A5-4E26-AC42-0AA0EC15AA48"); }
        }
    }
}