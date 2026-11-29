using System;
using System.IO;

using Grasshopper.Kernel;

namespace Pitta
{
    public class Pitta_LoadImage : ImageOutputComponent
    {
        /// <summary>
        /// Initializes a new instance of the Pitta_LoadImage class.
        /// </summary>
        public Pitta_LoadImage()
          : base("Load Image", "LoadImg",
              "Loads an image from a file path.",
              "Pitta", "Utility")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddTextParameter("File Path", "Path",
                "Path to the image file to load. A relative path (e.g. images\\photo.png) is read from the folder of this Grasshopper file", GH_ParamAccess.item);
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The loaded image." + ImageOutputNote, GH_ParamAccess.item);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            string typed = string.Empty;
            if (!DA.GetData(0, ref typed)) return;

            string path = DocumentPaths.Resolve(this, typed, out string problem);
            if (path == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, problem);
                return;
            }
            if (!File.Exists(path))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"File does not exist: {path}");
                return;
            }

            try
            {
                if (OutputSystemBitmap)
                {
                    // Loading System.Drawing.Bitmap without locking the file
                    System.Drawing.Bitmap sysBmp;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read))
                    using (var tempBmp = new System.Drawing.Bitmap(fs))
                    {
                        sysBmp = new System.Drawing.Bitmap(tempBmp);
                    }
                    SetImageOutput(DA, 0, sysBmp);
                }
                else
                {
                    // Loading Eto.Drawing.Bitmap natively
                    SetImageOutput(DA, 0, new Eto.Drawing.Bitmap(path));
                }
            }
            catch (Exception ex)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"Failed to load image: {ex.Message}");
            }
        }

        /// <summary>
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon => IconLoader.Get("LoadImage");

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("0E36460F-34A5-4E26-AC42-0AA0EC15AA48"); }
        }
    }
}
