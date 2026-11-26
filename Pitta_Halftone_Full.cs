using System;

using Grasshopper.Kernel;

namespace Pitta
{
    public class Pitta_Halftone_Full : HalftoneComponentBase
    {
        public Pitta_Halftone_Full()
          : base("Halftone", "HalftoneFull",
              "Create Halftone Geometry from an image. Outputs one entry per cell, so all outputs line up by index")
        {
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddCurveParameter("Geometry", "Geo", "One curve per cell; null where the cell is too small to draw", GH_ParamAccess.list);
            pManager.AddColourParameter("Colors", "Col", "Palette colour per cell", GH_ParamAccess.list);
            pManager.AddIntegerParameter("ColorIndices", "Ind", "Palette index per cell", GH_ParamAccess.list);
            pManager.AddPointParameter("Centers", "Cen", "Centre point per cell", GH_ParamAccess.list);
            pManager.AddNumberParameter("Radii", "Rad", "Radius per cell", GH_ParamAccess.list);
            pManager.AddRectangleParameter("BoundaryFrame", "Bounds", "Adjusted Boundary", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            Result result = ComputeFromInputs(DA);
            if (result == null) return;

            DA.SetDataList(0, result.Curves);
            DA.SetDataList(1, result.Colors);
            DA.SetDataList(2, result.ColorIndices);
            DA.SetDataList(3, result.Centers);
            DA.SetDataList(4, result.Radii);
            DA.SetData(5, result.Boundary);
        }

        protected override System.Drawing.Bitmap Icon
        {
            get { return null; }
        }

        public override Guid ComponentGuid
        {
            get { return new Guid("51e7af18-2512-4682-98e6-bf6cda64efa6"); }
        }
    }
}
