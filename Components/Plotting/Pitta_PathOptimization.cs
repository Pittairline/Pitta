using System;
using System.Collections.Generic;
using System.Linq;

using Grasshopper.Kernel;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_PathOptimization : GH_Component
    {
        public Pitta_PathOptimization()
          : base("Path Optimization", "PathOpt",
              "Optimizes the path of curves for pen plotting",
              "Pitta", "Plotting")
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddCurveParameter("Lines", "L", "The raw, unoptimized geometry you want to plot.", GH_ParamAccess.list);
            pManager.AddNumberParameter("GridSize", "S", "The physical dimension of your spatial bins.", GH_ParamAccess.item, 10.0);
            pManager.AddBooleanParameter("AllowFlipping", "F", "True prioritizes pure speed. False preserves original stroke direction.", GH_ParamAccess.item, true);
            pManager.AddPointParameter("StartLocation", "P", "The physical home or start position of your plotter head.", GH_ParamAccess.item, Point3d.Origin);
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddCurveParameter("OptimizedLines", "OL", "The final output. Reordered and potentially flipped.", GH_ParamAccess.list);
            pManager.AddLineParameter("PenUpPath", "PUP", "A visual representation of the air-travel path.", GH_ParamAccess.list);
            pManager.AddTextParameter("Metrics", "M", "A simple text readout of optimization metrics.", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            List<Curve> lines = new List<Curve>();
            double gridSize = 10.0;
            bool allowFlipping = true;
            Point3d startLocation = Point3d.Origin;

            if (!DA.GetDataList(0, lines)) return;
            if (!DA.GetData(1, ref gridSize)) return;
            if (!DA.GetData(2, ref allowFlipping)) return;
            DA.GetData(3, ref startLocation);

            if (lines == null || lines.Count == 0) return;

            var watch = System.Diagnostics.Stopwatch.StartNew();

            // Phase 1: Spatial Partitioning
            BoundingBox bbox = BoundingBox.Empty;
            List<Curve> validLines = new List<Curve>();
            foreach (var crv in lines)
            {
                if (crv != null && crv.IsValid)
                {
                    bbox.Union(crv.GetBoundingBox(true));
                    validLines.Add(crv);
                }
            }

            if (validLines.Count == 0) return;

            double gs = Math.Max(0.001, gridSize);
            int minY = (int)Math.Floor(bbox.Min.Y / gs);

            Dictionary<System.Drawing.Point, List<Curve>> grid = new Dictionary<System.Drawing.Point, List<Curve>>();

            foreach (var crv in validLines)
            {
                Point3d midPoint = crv.PointAtNormalizedLength(0.5);
                int cx = (int)Math.Floor(midPoint.X / gs);
                int cy = (int)Math.Floor(midPoint.Y / gs);
                System.Drawing.Point key = new System.Drawing.Point(cx, cy);

                if (!grid.ContainsKey(key))
                    grid[key] = new List<Curve>();
                
                grid[key].Add(crv);
            }

            // Phase 2: Macro Routing
            var sortedCells = grid.Keys.ToList();
            sortedCells.Sort((a, b) =>
            {
                int yCmp = a.Y.CompareTo(b.Y);
                if (yCmp != 0) return yCmp;

                int row = a.Y - minY;
                if (row % 2 == 0)
                    return a.X.CompareTo(b.X);
                else
                    return b.X.CompareTo(a.X);
            });

            // Calculate original distance
            double originalPenUpDist = 0;
            Point3d tempPos = startLocation;
            foreach (var crv in validLines)
            {
                originalPenUpDist += tempPos.DistanceTo(crv.PointAtStart);
                tempPos = crv.PointAtEnd;
            }

            // Phase 3: Micro Routing
            List<Curve> optimizedLines = new List<Curve>();
            List<Rhino.Geometry.Line> penUpLines = new List<Rhino.Geometry.Line>();
            Point3d currentPos = startLocation;
            double newPenUpDist = 0;

            foreach (var cellKey in sortedCells)
            {
                var cellLines = grid[cellKey];

                while (cellLines.Count > 0)
                {
                    int bestIdx = -1;
                    double bestDist = double.MaxValue;
                    bool flipBest = false;

                    for (int i = 0; i < cellLines.Count; i++)
                    {
                        var candidate = cellLines[i];
                        Point3d startP = candidate.PointAtStart;
                        double dStart = currentPos.DistanceTo(startP);

                        if (allowFlipping)
                        {
                            Point3d endP = candidate.PointAtEnd;
                            double dEnd = currentPos.DistanceTo(endP);
                            if (dEnd < bestDist && dEnd < dStart)
                            {
                                bestDist = dEnd;
                                bestIdx = i;
                                flipBest = true;
                            }
                        }

                        if (dStart < bestDist)
                        {
                            bestDist = dStart;
                            bestIdx = i;
                            flipBest = false;
                        }
                    }

                    var bestCrv = cellLines[bestIdx].DuplicateCurve();
                    cellLines.RemoveAt(bestIdx);

                    if (flipBest)
                    {
                        bestCrv.Reverse();
                    }

                    penUpLines.Add(new Rhino.Geometry.Line(currentPos, bestCrv.PointAtStart));
                    newPenUpDist += bestDist;

                    optimizedLines.Add(bestCrv);
                    currentPos = bestCrv.PointAtEnd;
                }
            }

            watch.Stop();
            string metrics = $"Original Pen-Up Distance: {originalPenUpDist:F2}\nOptimized Pen-Up Distance: {newPenUpDist:F2}\nComputation Time: {watch.ElapsedMilliseconds} ms";

            DA.SetDataList(0, optimizedLines);
            DA.SetDataList(1, penUpLines);
            DA.SetData(2, metrics);
        }

        protected override System.Drawing.Bitmap Icon
        {
            get
            {
                //You can add image files to your project resources and access them like this:
                // return Resources.IconForThisComponent;
                return null;
            }
        }

        public override Guid ComponentGuid
        {
            get { return new Guid("75AABC70-4F89-4C1C-81E9-A37C286D2E82"); }
        }
    }
}