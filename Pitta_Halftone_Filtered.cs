using System;
using System.Collections.Generic;

using Grasshopper.Kernel;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_Halftone_Filtered : HalftoneComponentBase
    {
        public Pitta_Halftone_Filtered()
          : base("Halftone Filtered", "HalftoneFiltered",
              "Create Halftone Geometry from an image, outputting only valid geometry and its corresponding data")
        {
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddCurveParameter("Geometry", "Geo", "Filtered Geometry", GH_ParamAccess.list);
            pManager.AddColourParameter("Colors", "Col", "Filtered Colors", GH_ParamAccess.list);
            pManager.AddIntegerParameter("ColorIndices", "Ind", "Filtered Color Indices", GH_ParamAccess.list);
            pManager.AddPointParameter("Centers", "Cen", "Filtered Centers", GH_ParamAccess.list);
            pManager.AddNumberParameter("Radii", "Rad", "Filtered Radii", GH_ParamAccess.list);
            pManager.AddRectangleParameter("BoundaryFrame", "Bounds", "Adjusted Boundary", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            Result result = ComputeFromInputs(DA);
            if (result == null) return;

            var finalCurves = new List<Curve>();
            var finalColors = new List<System.Drawing.Color>();
            var finalIndices = new List<int>();
            var finalCenters = new List<Point3d>();
            var finalRadii = new List<double>();

            for (int i = 0; i < result.Curves.Length; i++)
            {
                if (result.Curves[i] != null)
                {
                    finalCurves.Add(result.Curves[i]);
                    finalColors.Add(result.Colors[i]);
                    finalIndices.Add(result.ColorIndices[i]);
                    finalCenters.Add(result.Centers[i]);
                    finalRadii.Add(result.Radii[i]);
                }
            }

            DA.SetDataList(0, finalCurves);
            DA.SetDataList(1, finalColors);
            DA.SetDataList(2, finalIndices);
            DA.SetDataList(3, finalCenters);
            DA.SetDataList(4, finalRadii);
            DA.SetData(5, result.Boundary);
        }

        protected override System.Drawing.Bitmap Icon
        {
            get { return null; }
        }

        public override Guid ComponentGuid
        {
            get { return new Guid("3a300065-110f-4bf8-b442-457786da4a3a"); }
        }
    }
}
