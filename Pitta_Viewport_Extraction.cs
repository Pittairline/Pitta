using System;
using System.Collections.Generic;

using Grasshopper.Kernel;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_Viewport_Extraction : GH_Component
    {
        /// <summary>
        /// Initializes a new instance of the MyComponent1 class.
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
            pManager.AddBooleanParameter("Run", "Run", "Boolean Input to extract the current view. Use a button to trigger", GH_ParamAccess.item);
            pManager.AddTextParameter("Viewport Name", "VN", "The exact Name of the viewport. If omitted, Active Viewport will be used", GH_ParamAccess.item);
            pManager[1].Optional = true;
            pManager.AddBooleanParameter("Eto/System", "E/S", "Boolean to change from Eto to System Output, Eto (False) is Standard", GH_ParamAccess.item, false);
            pManager[2].Optional = true;
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Image", "The output Image, by Default as Eto.Drawing.Bitmap", GH_ParamAccess.item);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            bool run = false;
            if (!DA.GetData(0, ref run) || !run)
                return;

            string viewportName = string.Empty;
            DA.GetData(1, ref viewportName);

            bool systemOutput = false;
            DA.GetData(2, ref systemOutput);

            Rhino.Display.RhinoView view = null;

            if (string.IsNullOrEmpty(viewportName))
            {
                view = Rhino.RhinoDoc.ActiveDoc.Views.ActiveView;
            }
            else
            {
                view = Rhino.RhinoDoc.ActiveDoc.Views.Find(viewportName, false);
            }

            if (view == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Viewport not found.");
                return;
            }

            System.Drawing.Bitmap sysBmp = view.CaptureToBitmap(new System.Drawing.Size(view.ActiveViewport.Size.Width, view.ActiveViewport.Size.Height));

            if (sysBmp != null)
            {
                if (systemOutput)
                {
                    DA.SetData(0, sysBmp);
                }
                else
                {
                    var etoBmp = Rhino.UI.EtoExtensions.ToEto(sysBmp);
                    DA.SetData(0, etoBmp);
                }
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