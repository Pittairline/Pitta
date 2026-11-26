using System;
using System.Collections.Generic;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_Field_OnSurface : GH_Component
    {
        public Pitta_Field_OnSurface()
          : base("Streamlines on Surface", "FieldSurf",
              "EXPERIMENTAL: Traces continuous vector field streamlines across curved geometry using RK4 integration and geometric reprojection.",
              "Pitta", "Experimental")
        {
            Message = "Experimental";
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBrepParameter("Surface", "S", "The base geometry (Brep or Surface) constraining the streamlines.", GH_ParamAccess.item);
            pManager.AddPointParameter("Seeds", "Seeds", "Initial starting points for the integration.", GH_ParamAccess.list);
            pManager.AddFieldParameter("Field", "F", "Native Grasshopper Vector Field (Point Charge, Spin Force, Line Charge, Merge Fields, etc.).", GH_ParamAccess.item);
            pManager.AddNumberParameter("StepSize", "Step", "Incremental distance Delta s per integration step.", GH_ParamAccess.item, 0.1);
            pManager.AddIntegerParameter("MaxSteps", "Max", "Upper loop boundary to prevent infinite loops.", GH_ParamAccess.item, 500);
            pManager.AddIntegerParameter("Direction", "Dir", "Directional mode: 0 (Bidirectional), 1 (Forward), -1 (Backward). Right-click for options.", GH_ParamAccess.item, 0);

            pManager[3].Optional = true;
            pManager[4].Optional = true;
            pManager[5].Optional = true;

            var direction = (Param_Integer)pManager[5];
            direction.AddNamedValue("Bidirectional", 0);
            direction.AddNamedValue("Forward", 1);
            direction.AddNamedValue("Backward", -1);
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddCurveParameter("Curves", "C", "Streamline curve per seed, pinned to the surface manifold. Null where tracing failed, so all outputs line up with the seeds.", GH_ParamAccess.list);
            pManager.AddPointParameter("EndPoints", "EndPoints", "Terminal position per seed where the streamline stopped.", GH_ParamAccess.list);
            pManager.AddTextParameter("StopReasons", "StopReasons", "Diagnostic log per seed (e.g., 'Hit Boundary', 'Singularity', 'Max Steps Reached').", GH_ParamAccess.list);
        }

        /// <summary>
        /// Solves a single iteration of Grasshopper data.
        /// </summary>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            Brep brep = null;
            List<Point3d> seeds = new List<Point3d>();
            GH_Field field = null;
            double stepSize = 0.1;
            int maxSteps = 500;
            int direction = 0;

            if (!DA.GetData(0, ref brep) || brep == null || !brep.IsValid) return;
            if (!DA.GetDataList(1, seeds) || seeds.Count == 0) return;
            if (!DA.GetData(2, ref field) || field == null) return;

            DA.GetData(3, ref stepSize);
            DA.GetData(4, ref maxSteps);
            DA.GetData(5, ref direction);

            if (stepSize <= 0.0) stepSize = 0.1;
            if (maxSteps <= 0) maxSteps = 500;

            List<Curve> outCurves = new List<Curve>();
            List<Point3d> outEndPoints = new List<Point3d>();
            List<string> outStopReasons = new List<string>();

            for (int seedIdx = 0; seedIdx < seeds.Count; seedIdx++)
            {
                Point3d seed = seeds[seedIdx];

                // 1. Initial Seed Validation and Unbounded Projection to Brep Manifold
                if (!ProjectToBrep(brep, seed, out Point3d snappedSeed, out BrepFace face, out double u, out double v, out Vector3d seedNormal, out bool isInside))
                {
                    outCurves.Add(null);
                    outEndPoints.Add(seed);
                    outStopReasons.Add("Seed Projection Failed");
                    continue;
                }

                if (!isInside)
                {
                    outCurves.Add(null);
                    outEndPoints.Add(snappedSeed);
                    outStopReasons.Add("Seed Outside Surface Boundary");
                    continue;
                }

                if (direction == 0)
                {
                    // Bidirectional tracing: Forward and Backward
                    List<Point3d> ptsFwd = IntegrateStreamline(brep, snappedSeed, field, stepSize, maxSteps, 1.0, out string reasonFwd);
                    List<Point3d> ptsBwd = IntegrateStreamline(brep, snappedSeed, field, stepSize, maxSteps, -1.0, out string reasonBwd);

                    // Combine backward (reversed, excluding common seed) + forward
                    List<Point3d> combinedPts = new List<Point3d>();
                    for (int i = ptsBwd.Count - 1; i >= 1; i--)
                    {
                        combinedPts.Add(ptsBwd[i]);
                    }
                    combinedPts.AddRange(ptsFwd);

                    string combinedReason = $"Backward: {reasonBwd} | Forward: {reasonFwd}";
                    Point3d terminalPt = ptsFwd.Count > 0 ? ptsFwd[ptsFwd.Count - 1] : snappedSeed;
                    Curve curve = BuildCurve(combinedPts);

                    if (curve != null)
                    {
                        outCurves.Add(curve);
                        outEndPoints.Add(terminalPt);
                        outStopReasons.Add(combinedReason);
                    }
                    else
                    {
                        outCurves.Add(null);
                        outEndPoints.Add(snappedSeed);
                        outStopReasons.Add($"Insufficient Points ({combinedReason})");
                    }
                }
                else
                {
                    // Unidirectional tracing (Forward or Backward)
                    double dirSign = direction < 0 ? -1.0 : 1.0;
                    List<Point3d> pts = IntegrateStreamline(brep, snappedSeed, field, stepSize, maxSteps, dirSign, out string reason);
                    Point3d terminalPt = pts.Count > 0 ? pts[pts.Count - 1] : snappedSeed;
                    Curve curve = BuildCurve(pts);

                    if (curve != null)
                    {
                        outCurves.Add(curve);
                        outEndPoints.Add(terminalPt);
                        outStopReasons.Add(reason);
                    }
                    else
                    {
                        outCurves.Add(null);
                        outEndPoints.Add(snappedSeed);
                        outStopReasons.Add($"Insufficient Points ({reason})");
                    }
                }
            }

            DA.SetDataList(0, outCurves);
            DA.SetDataList(1, outEndPoints);
            DA.SetDataList(2, outStopReasons);
        }

        /// <summary>
        /// Performs numerical streamline integration along the surface tangent field using RK4 solver with manifold reprojection.
        /// </summary>
        private static List<Point3d> IntegrateStreamline(
            Brep brep,
            Point3d startPt,
            GH_Field field,
            double stepSize,
            int maxSteps,
            double dirSign,
            out string stopReason)
        {
            List<Point3d> pts = new List<Point3d> { startPt };
            Point3d currentPt = startPt;
            stopReason = "Max Steps Reached";

            const double singularityThreshold = 1e-12;

            for (int step = 0; step < maxSteps; step++)
            {
                // 1. Evaluate Native Grasshopper Field at Current Position using TensorAt
                Vector3d rawV = field.TensorAt(currentPt);
                if (rawV.Length < singularityThreshold)
                {
                    stopReason = "Singularity (Zero Field Force)";
                    break;
                }

                // 2. Compute Initial Tangent Vector (k1) at Current Point
                if (!GetSurfaceTangent(brep, currentPt, rawV, dirSign, out Vector3d k1))
                {
                    stopReason = "Normal Singularity (No Tangent Component)";
                    break;
                }

                // 3. RK4 Sub-Step 1: Estimate midpoint at p + 0.5 * h * k1
                Point3d p2_est = currentPt + (0.5 * stepSize) * k1;
                if (!ProjectToBrep(brep, p2_est, out Point3d p2_proj, out _, out _, out _, out _, out _))
                {
                    p2_proj = p2_est;
                }
                Vector3d v2 = field.TensorAt(p2_proj);
                if (!GetSurfaceTangent(brep, p2_proj, v2, dirSign, out Vector3d k2))
                {
                    k2 = k1;
                }

                // 4. RK4 Sub-Step 2: Estimate midpoint at p + 0.5 * h * k2
                Point3d p3_est = currentPt + (0.5 * stepSize) * k2;
                if (!ProjectToBrep(brep, p3_est, out Point3d p3_proj, out _, out _, out _, out _, out _))
                {
                    p3_proj = p3_est;
                }
                Vector3d v3 = field.TensorAt(p3_proj);
                if (!GetSurfaceTangent(brep, p3_proj, v3, dirSign, out Vector3d k3))
                {
                    k3 = k2;
                }

                // 5. RK4 Sub-Step 3: Estimate endpoint at p + h * k3
                Point3d p4_est = currentPt + stepSize * k3;
                if (!ProjectToBrep(brep, p4_est, out Point3d p4_proj, out _, out _, out _, out _, out _))
                {
                    p4_proj = p4_est;
                }
                Vector3d v4 = field.TensorAt(p4_proj);
                if (!GetSurfaceTangent(brep, p4_proj, v4, dirSign, out Vector3d k4))
                {
                    k4 = k3;
                }

                // 6. Weighted RK4 Direction
                Vector3d stepDir = (1.0 / 6.0) * (k1 + 2.0 * k2 + 2.0 * k3 + k4);
                if (stepDir.Length < 1e-12 || !stepDir.Unitize())
                {
                    stepDir = k1;
                }

                // 7. Step Forward and Reproject onto Brep Manifold
                Point3d nextCandidate = currentPt + stepSize * stepDir;
                if (!ProjectToBrep(brep, nextCandidate, out Point3d nextPt, out _, out _, out _, out _, out bool nextInside))
                {
                    stopReason = "Projection Failed";
                    break;
                }

                // 8. Boundary Validation & Precision Trimming
                if (!nextInside)
                {
                    Point3d boundaryPt = FindBoundaryIntersection(brep, currentPt, nextCandidate);
                    if (boundaryPt.DistanceTo(currentPt) > 1e-8)
                    {
                        pts.Add(boundaryPt);
                    }
                    stopReason = "Hit Boundary";
                    break;
                }

                // 9. Stagnation Detection
                if (currentPt.DistanceTo(nextPt) < Math.Min(stepSize * 1e-4, 1e-8))
                {
                    stopReason = "Stagnation";
                    break;
                }

                pts.Add(nextPt);
                currentPt = nextPt;
            }

            return pts;
        }

        /// <summary>
        /// Projects a 3D field vector onto the local surface tangent plane and unitizes the resulting direction.
        /// </summary>
        private static bool GetSurfaceTangent(
            Brep brep,
            Point3d p,
            Vector3d rawV,
            double dirSign,
            out Vector3d unitTangent)
        {
            unitTangent = Vector3d.Zero;

            if (rawV.Length < 1e-12)
            {
                return false;
            }

            if (!ProjectToBrep(brep, p, out Point3d ptOnSurf, out BrepFace face, out double u, out double v, out Vector3d normal, out _))
            {
                return false;
            }

            if (!normal.Unitize())
            {
                return false;
            }

            // Project vector onto tangent plane: v_tangent = v - (v . n)n
            Vector3d vTangent = rawV - (rawV * normal) * normal;
            vTangent *= dirSign;

            if (vTangent.Length < 1e-12 || !vTangent.Unitize())
            {
                return false;
            }

            unitTangent = vTangent;
            return true;
        }

        /// <summary>
        /// Robust unbounded projection of a 3D point onto the Brep manifold with accurate face normal and trim boundary checking.
        /// </summary>
        private static bool ProjectToBrep(
            Brep brep,
            Point3d p,
            out Point3d closestPoint,
            out BrepFace closestFace,
            out double u,
            out double v,
            out Vector3d normal,
            out bool isInsideBoundary)
        {
            closestPoint = p;
            closestFace = null;
            u = 0;
            v = 0;
            normal = Vector3d.ZAxis;
            isInsideBoundary = true;

            if (brep == null || !brep.IsValid) return false;

            // Unbounded manifold projection (always finds the nearest point on the Brep)
            closestPoint = brep.ClosestPoint(p);
            if (!closestPoint.IsValid) return false;

            // Find closest face and parameter coordinates
            double minFaceDistSq = double.MaxValue;
            BrepFace bestFace = null;
            double bestU = 0, bestV = 0;
            Vector3d bestNormal = Vector3d.ZAxis;
            bool bestInside = true;

            for (int i = 0; i < brep.Faces.Count; i++)
            {
                BrepFace face = brep.Faces[i];
                if (face.ClosestPoint(closestPoint, out double fu, out double fv))
                {
                    Point3d ptOnFace = face.PointAt(fu, fv);
                    double distSq = closestPoint.DistanceToSquared(ptOnFace);
                    if (distSq < minFaceDistSq)
                    {
                        minFaceDistSq = distSq;
                        bestFace = face;
                        bestU = fu;
                        bestV = fv;

                        Vector3d n = face.NormalAt(fu, fv);
                        if (face.OrientationIsReversed) n.Reverse();
                        if (n.Unitize()) bestNormal = n;

                        PointFaceRelation rel = face.IsPointOnFace(fu, fv);
                        bestInside = (rel != PointFaceRelation.Exterior);
                    }
                }
            }

            if (bestFace != null)
            {
                closestFace = bestFace;
                u = bestU;
                v = bestV;
                normal = bestNormal;
                isInsideBoundary = bestInside;
                return true;
            }

            return true;
        }

        /// <summary>
        /// Locates the precise boundary crossing using binary search between an inside point and outside candidate point.
        /// </summary>
        private static Point3d FindBoundaryIntersection(Brep brep, Point3d insidePt, Point3d outsidePt)
        {
            Point3d a = insidePt;
            Point3d b = outsidePt;
            Point3d lastValidInside = insidePt;

            for (int i = 0; i < 10; i++)
            {
                Point3d mid = 0.5 * (a + b);
                if (ProjectToBrep(brep, mid, out Point3d projMid, out _, out _, out _, out _, out bool isInside))
                {
                    if (isInside)
                    {
                        a = mid;
                        lastValidInside = projMid;
                    }
                    else
                    {
                        b = mid;
                    }
                }
                else
                {
                    b = mid;
                }
            }

            return lastValidInside;
        }

        /// <summary>
        /// Reconstructs a smooth interpolated NURBS curve or polyline fallback from traced points.
        /// </summary>
        private static Curve BuildCurve(List<Point3d> points)
        {
            if (points == null || points.Count < 2)
            {
                return null;
            }

            // Filter out duplicate or near-coincident consecutive points
            List<Point3d> cleanPts = new List<Point3d>(points.Count) { points[0] };
            for (int i = 1; i < points.Count; i++)
            {
                if (points[i].DistanceTo(cleanPts[cleanPts.Count - 1]) > 1e-8)
                {
                    cleanPts.Add(points[i]);
                }
            }

            if (cleanPts.Count < 2)
            {
                return null;
            }

            if (cleanPts.Count == 2)
            {
                return new LineCurve(cleanPts[0], cleanPts[1]);
            }

            // Create smooth interpolated curve
            Curve interpolated = Curve.CreateInterpolatedCurve(cleanPts, 3);
            if (interpolated != null && interpolated.IsValid)
            {
                return interpolated;
            }

            // Fallback to Polyline NURBS
            Polyline pl = new Polyline(cleanPts);
            return pl.ToNurbsCurve();
        }

        /// <summary>
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon => IconLoader.Get("StreamlinesOnSurface");

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid => new Guid("218F3E5F-41C5-43B7-BF84-7FF1F4658FEF");
    }
}