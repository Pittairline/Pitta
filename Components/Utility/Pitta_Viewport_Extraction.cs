using System;

using Grasshopper.Kernel;

namespace Pitta
{
    public class Pitta_Viewport_Extraction : ImageOutputComponent
    {
        /// <summary>
        /// Initializes a new instance of the Pitta_Viewport_Extraction class.
        /// </summary>
        public Pitta_Viewport_Extraction()
          : base("Extract Viewport Image", "ExtractView",
              "Extract the view from a specified viewport",
              "Pitta", "Utility")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Set to true to extract the current view. Use a button to trigger", GH_ParamAccess.item, false);
            pManager.AddTextParameter("Viewport Name", "VN", "The exact Name of the viewport. If omitted, Active Viewport will be used", GH_ParamAccess.item);
            pManager[1].Optional = true;
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The captured viewport image." + ImageOutputNote, GH_ParamAccess.item);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            bool run = false;
            DA.GetData(0, ref run);
            if (!run)
                return;

            string viewportName = string.Empty;
            DA.GetData(1, ref viewportName);

            Rhino.RhinoDoc doc = Rhino.RhinoDoc.ActiveDoc;
            if (doc == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "No active Rhino document.");
                return;
            }

            Rhino.Display.RhinoView view = string.IsNullOrEmpty(viewportName)
                ? doc.Views.ActiveView
                : doc.Views.Find(viewportName, false);

            if (view == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Viewport not found.");
                return;
            }

            System.Drawing.Bitmap sysBmp = view.CaptureToBitmap(new System.Drawing.Size(view.ActiveViewport.Size.Width, view.ActiveViewport.Size.Height));

            if (sysBmp != null)
            {
                SetImageOutput(DA, 0, sysBmp);
            }
            else
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Failed to capture viewport.");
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
            get { return new Guid("9C075D23-9508-4BB2-83BD-88A69747468E"); }
        }
    }
}
