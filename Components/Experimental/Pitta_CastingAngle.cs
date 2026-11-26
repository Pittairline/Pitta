using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;

using Grasshopper.Kernel;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace Pitta
{
    public class Pitta_CastingAngle : GH_Component
    {
        private enum DraftStatus
        {
            Clear,       // Green: draft angle >= MinDraftDeg and not trapped
            Shallow,     // Yellow: 0 <= draft angle < MinDraftDeg and not trapped
            BackDraft,   // Red: draft angle < 0 (points away from mold pull)
            Trapped      // Dark Red: positive draft but trapped beneath an overhang
        }

        private static readonly Color ColorClear = Color.FromArgb(46, 204, 113);     // Emerald Green
        private static readonly Color ColorShallow = Color.FromArgb(241, 196, 15);   // Amber / Gold
        private static readonly Color ColorBackDraft = Color.FromArgb(231, 76, 60);  // Crimson Red
        private static readonly Color ColorTrapped = Color.FromArgb(192, 57, 43);    // Dark Coral Red

        /// <summary>
        /// Initializes a new instance of the Pitta_CastingAngle class.
        /// </summary>
        public Pitta_CastingAngle()
          : base("Casting & Moldability Analysis", "CastingAngle",
              "EXPERIMENTAL: Evaluates part geometry (Brep or Mesh) for casting and mold feasibility using local draft angle checks and raycast mold-trapping detection.",
              "Pitta", "Experimental")
        {
            Message = "Experimental";
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGeometryParameter("PartGeometry", "Part", "Part geometry (Brep, Mesh, Extrusion, or SubD) to evaluate for casting.", GH_ParamAccess.item);
            pManager.AddVectorParameter("PullDirection", "Dir", "Demolding / mold pull vector direction (e.g. +Z).", GH_ParamAccess.item, Vector3d.ZAxis);
            pManager.AddNumberParameter("MinDraftDeg", "Draft", "Minimum required draft angle in degrees (e.g. 1.0°). Faces below this angle are flagged.", GH_ParamAccess.item, 1.0);
            pManager.AddBooleanParameter("CheckTrapping", "Trap", "If true, shoots rays along the pull vector to detect undercut pockets / mold traps beneath overhangs.", GH_ParamAccess.item, true);
            pManager.AddBooleanParameter("BiDirectional", "BiDir", "If true, evaluates a two-part split mold simultaneously (+V and -V pull directions).", GH_ParamAccess.item, false);

            pManager[1].Optional = true;
            pManager[2].Optional = true;
            pManager[3].Optional = true;
            pManager[4].Optional = true;
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddBooleanParameter("IsCastable", "Castable", "True if the part has zero violating undercut or trapped faces.", GH_ParamAccess.item);
            pManager.AddMeshParameter("AnalysisMesh", "Mesh", "Color-coded mesh (Green = Clear, Yellow = Shallow, Red = Back-draft / Trapped).", GH_ParamAccess.item);
            pManager.AddMeshParameter("UndercutMesh", "Undercut", "Extracted sub-mesh containing only trapped and undercut violating faces.", GH_ParamAccess.item);
            pManager.AddTextParameter("Report", "Report", "Comprehensive casting feasibility and face statistics report.", GH_ParamAccess.item);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            GeometryBase inputGeom = null;
            Vector3d pullDir = Vector3d.ZAxis;
            double minDraftDeg = 1.0;
            bool checkTrapping = true;
            bool biDirectional = false;

            if (!DA.GetData(0, ref inputGeom) || inputGeom == null) return;
            DA.GetData(1, ref pullDir);
            DA.GetData(2, ref minDraftDeg);
            DA.GetData(3, ref checkTrapping);
            DA.GetData(4, ref biDirectional);

            if (!pullDir.IsValid || pullDir.Length < 1e-9)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Pull direction vector is zero or invalid. Defaulting to +Z axis (0, 0, 1).");
                pullDir = Vector3d.ZAxis;
            }
            pullDir.Unitize();

            minDraftDeg = Math.Max(0.0, Math.Min(89.9, minDraftDeg));

            Stopwatch stopwatch = Stopwatch.StartNew();

            // 1. Geometry Ingestion & Conversion
            Mesh mesh = ConvertToMesh(inputGeom);
            if (mesh == null || mesh.Faces.Count == 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Could not convert input geometry to a valid mesh for analysis.");
                return;
            }

            // Ensure normals are computed
            mesh.Normals.ComputeNormals();
            mesh.FaceNormals.ComputeFaceNormals();
            mesh.Compact();

            int faceCount = mesh.Faces.Count;
            BoundingBox bbox = mesh.GetBoundingBox(true);
            double bboxDiag = bbox.Diagonal.Length;
            double offsetDist = Math.Max(1e-4, bboxDiag * 0.0005);

            // 2. Parallel Face Evaluation
            DraftStatus[] statuses = new DraftStatus[faceCount];

            Parallel.For(0, faceCount, i =>
            {
                if (biDirectional)
                {
                    statuses[i] = EvaluateFaceBiDirectional(mesh, i, pullDir, minDraftDeg, checkTrapping, offsetDist);
                }
                else
                {
                    statuses[i] = EvaluateFace(mesh, i, pullDir, minDraftDeg, checkTrapping, offsetDist);
                }
            });

            // 3. Construct Visual Analysis Mesh and Extracted Undercut Mesh
            Mesh analysisMesh = new Mesh();
            Mesh undercutMesh = new Mesh();

            int clearCount = 0;
            int shallowCount = 0;
            int backDraftCount = 0;
            int trappedCount = 0;

            for (int i = 0; i < faceCount; i++)
            {
                DraftStatus status = statuses[i];
                Color col;
                switch (status)
                {
                    case DraftStatus.Clear:
                        clearCount++;
                        col = ColorClear;
                        break;
                    case DraftStatus.Shallow:
                        shallowCount++;
                        col = ColorShallow;
                        break;
                    case DraftStatus.BackDraft:
                        backDraftCount++;
                        col = ColorBackDraft;
                        break;
                    case DraftStatus.Trapped:
                        trappedCount++;
                        col = ColorTrapped;
                        break;
                    default:
                        col = ColorBackDraft;
                        break;
                }

                MeshFace f = mesh.Faces[i];
                Point3d v0 = mesh.Vertices[f.A];
                Point3d v1 = mesh.Vertices[f.B];
                Point3d v2 = mesh.Vertices[f.C];

                // Append to unwelded AnalysisMesh for crisp per-face visualization
                int aIdx = analysisMesh.Vertices.Count;
                analysisMesh.Vertices.Add(v0);
                analysisMesh.Vertices.Add(v1);
                analysisMesh.Vertices.Add(v2);
                analysisMesh.VertexColors.Add(col);
                analysisMesh.VertexColors.Add(col);
                analysisMesh.VertexColors.Add(col);

                if (f.IsQuad)
                {
                    Point3d v3 = mesh.Vertices[f.D];
                    analysisMesh.Vertices.Add(v3);
                    analysisMesh.VertexColors.Add(col);
                    analysisMesh.Faces.AddFace(aIdx, aIdx + 1, aIdx + 2, aIdx + 3);
                }
                else
                {
                    analysisMesh.Faces.AddFace(aIdx, aIdx + 1, aIdx + 2);
                }

                // Append violating faces to UndercutMesh
                if (status != DraftStatus.Clear)
                {
                    int uIdx = undercutMesh.Vertices.Count;
                    undercutMesh.Vertices.Add(v0);
                    undercutMesh.Vertices.Add(v1);
                    undercutMesh.Vertices.Add(v2);
                    undercutMesh.VertexColors.Add(col);
                    undercutMesh.VertexColors.Add(col);
                    undercutMesh.VertexColors.Add(col);

                    if (f.IsQuad)
                    {
                        Point3d v3 = mesh.Vertices[f.D];
                        undercutMesh.Vertices.Add(v3);
                        undercutMesh.VertexColors.Add(col);
                        undercutMesh.Faces.AddFace(uIdx, uIdx + 1, uIdx + 2, uIdx + 3);
                    }
                    else
                    {
                        undercutMesh.Faces.AddFace(uIdx, uIdx + 1, uIdx + 2);
                    }
                }
            }

            analysisMesh.Normals.ComputeNormals();
            analysisMesh.FaceNormals.ComputeFaceNormals();

            if (undercutMesh.Faces.Count > 0)
            {
                undercutMesh.Normals.ComputeNormals();
                undercutMesh.FaceNormals.ComputeFaceNormals();
            }

            stopwatch.Stop();

            // 4. Statistics & Reporting
            int totalViolations = shallowCount + backDraftCount + trappedCount;
            double passRate = faceCount > 0 ? (100.0 * clearCount / faceCount) : 0.0;
            bool isCastable = (totalViolations == 0);

            string moldMode = biDirectional ? "Bi-Directional (Two-Part Split Mold)" : "Single-Direction Mold";
            string castStatusStr = isCastable ? "PASSED (Fully Castable)" : "FAILED (Violations / Undercuts Detected)";

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== Pitta Casting & Moldability Analysis ===");
            sb.AppendLine($"Result: {castStatusStr}");
            sb.AppendLine($"Mold Mode: {moldMode}");
            sb.AppendLine($"Pull Vector: [{pullDir.X:F3}, {pullDir.Y:F3}, {pullDir.Z:F3}]");
            sb.AppendLine($"Min Required Draft: {minDraftDeg:F2}°");
            sb.AppendLine($"Trapping Raycast Check: {(checkTrapping ? "Enabled" : "Disabled")}");
            sb.AppendLine();
            sb.AppendLine("--- Face Breakdown ---");
            sb.AppendLine($"Total Mesh Faces: {faceCount:N0}");
            sb.AppendLine($"  [Green]   Clear Draft (≥ {minDraftDeg:F2}°): {clearCount:N0} ({passRate:F2}%)");
            sb.AppendLine($"  [Yellow]  Shallow Draft (< {minDraftDeg:F2}°): {shallowCount:N0} ({(faceCount > 0 ? 100.0 * shallowCount / faceCount : 0.0):F2}%)");
            sb.AppendLine($"  [Red]     Back-Draft (Negative Angle): {backDraftCount:N0} ({(faceCount > 0 ? 100.0 * backDraftCount / faceCount : 0.0):F2}%)");
            if (checkTrapping)
            {
                sb.AppendLine($"  [DarkRed] Trapped / Occluded Pockets: {trappedCount:N0} ({(faceCount > 0 ? 100.0 * trappedCount / faceCount : 0.0):F2}%)");
            }
            sb.AppendLine();
            sb.AppendLine($"Total Violating Faces: {totalViolations:N0} ({(faceCount > 0 ? 100.0 * totalViolations / faceCount : 0.0):F2}%)");
            sb.AppendLine($"Overall Pass Rate: {passRate:F2}%");
            sb.AppendLine($"Computation Time: {stopwatch.ElapsedMilliseconds} ms");

            // 5. Set Outputs
            DA.SetData(0, isCastable);
            DA.SetData(1, analysisMesh);
            DA.SetData(2, undercutMesh.Faces.Count > 0 ? undercutMesh : null);
            DA.SetData(3, sb.ToString());
        }

        /// <summary>
        /// Converts various Rhino GeometryBase types (Brep, Mesh, Extrusion, SubD) to a unified render mesh.
        /// </summary>
        private static Mesh ConvertToMesh(GeometryBase geom)
        {
            if (geom == null) return null;

            if (geom is Mesh directMesh)
            {
                return directMesh.DuplicateMesh();
            }

            if (geom is Brep brep)
            {
                Mesh combined = new Mesh();
                Mesh[] meshes = Mesh.CreateFromBrep(brep, MeshingParameters.FastRenderMesh);
                if (meshes != null)
                {
                    foreach (var m in meshes)
                    {
                        if (m != null && m.IsValid)
                            combined.Append(m);
                    }
                }
                return combined;
            }

            if (geom is Extrusion ext)
            {
                Brep extBrep = ext.ToBrep();
                if (extBrep != null)
                {
                    return ConvertToMesh(extBrep);
                }
            }

            if (geom is SubD subD)
            {
                Mesh subDMesh = Mesh.CreateFromSubD(subD, 2);
                if (subDMesh != null && subDMesh.IsValid)
                    return subDMesh;
            }

            return null;
        }

        /// <summary>
        /// Evaluates a single face against a single demolding pull vector.
        /// </summary>
        private static DraftStatus EvaluateFace(
            Mesh mesh,
            int faceIndex,
            Vector3d dir,
            double minDraftDeg,
            bool checkTrapping,
            double offsetDist)
        {
            Point3d center = mesh.Faces.GetFaceCenter(faceIndex);
            Vector3d normal = (Vector3d)mesh.FaceNormals[faceIndex];

            if (normal.Length < 1e-9)
            {
                MeshFace f = mesh.Faces[faceIndex];
                Point3d pa = mesh.Vertices[f.A];
                Point3d pb = mesh.Vertices[f.B];
                Point3d pc = mesh.Vertices[f.C];
                normal = Vector3d.CrossProduct(pb - pa, pc - pa);
                if (normal.Length > 1e-9) normal.Unitize();
                else normal = dir;
            }
            else
            {
                normal.Unitize();
            }

            double dot = normal * dir;
            dot = Math.Max(-1.0, Math.Min(1.0, dot));

            // Draft angle: 90° - AngleBetween(normal, dir) = arcsin(dot)
            double draftAngleDeg = Math.Asin(dot) * (180.0 / Math.PI);

            if (draftAngleDeg < 0.0)
            {
                return DraftStatus.BackDraft;
            }

            // Raycast line-of-sight test to detect mold trapping beneath overhangs
            if (checkTrapping)
            {
                Point3d rayOrigin = center + normal * (offsetDist * 0.2) + dir * offsetDist;
                Ray3d ray = new Ray3d(rayOrigin, dir);
                double t = Intersection.MeshRay(mesh, ray);
                if (t > offsetDist)
                {
                    return DraftStatus.Trapped;
                }
            }

            if (draftAngleDeg < minDraftDeg)
            {
                return DraftStatus.Shallow;
            }

            return DraftStatus.Clear;
        }

        /// <summary>
        /// Evaluates a single face for a two-part split mold (+V and -V pull directions).
        /// </summary>
        private static DraftStatus EvaluateFaceBiDirectional(
            Mesh mesh,
            int faceIndex,
            Vector3d dir,
            double minDraftDeg,
            bool checkTrapping,
            double offsetDist)
        {
            DraftStatus posStatus = EvaluateFace(mesh, faceIndex, dir, minDraftDeg, checkTrapping, offsetDist);
            DraftStatus negStatus = EvaluateFace(mesh, faceIndex, -dir, minDraftDeg, checkTrapping, offsetDist);

            // If it can clearly demold in either +V or -V
            if (posStatus == DraftStatus.Clear || negStatus == DraftStatus.Clear)
                return DraftStatus.Clear;

            // If it has shallow draft in either +V or -V (and not trapped)
            if (posStatus == DraftStatus.Shallow || negStatus == DraftStatus.Shallow)
                return DraftStatus.Shallow;

            // If either direction is trapped by an overhang
            if (posStatus == DraftStatus.Trapped || negStatus == DraftStatus.Trapped)
                return DraftStatus.Trapped;

            // Otherwise, it is back-draft in both directions
            return DraftStatus.BackDraft;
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
            get { return new Guid("27140FDE-129D-45E7-8981-B12088F8CD24"); }
        }
    }
}