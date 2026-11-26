using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

using Eto.Forms;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_GCodeGenerator : GH_Component
    {
        private List<string> m_gCodeLines = new List<string>();

        /// <summary>
        /// Initializes a new instance of the Pitta_GCodeGenerator class.
        /// </summary>
        public Pitta_GCodeGenerator()
          : base("G-Code Generator", "GCode",
              "Generates G-code from polylines and points. All branches of the input tree are written, in order, into one program.",
              "Pitta", "Plotting")
        {
        }

        public override void CreateAttributes()
        {
            m_attributes = new ExportButtonAttributes(this);
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGeometryParameter("Geometry", "G", "Polylines and points to plot. Other curves are converted to polylines using the document tolerance. A data tree is written branch by branch into a single program.", GH_ParamAccess.tree);
            pManager.AddNumberParameter("Travel Speed", "St", "Movement speed in mm/s when pen is up (G0).", GH_ParamAccess.item, 50.0);
            pManager.AddNumberParameter("Draw Speed", "Sd", "Movement speed in mm/s when pen is drawing (G1).", GH_ParamAccess.item, 25.0);
            pManager.AddNumberParameter("Z-Lift Speed", "Sz", "Vertical plunge/retract speed in mm/s.", GH_ParamAccess.item, 10.0);
            pManager.AddNumberParameter("Z Retract", "Zr", "Absolute Z height for safe travel clearance (Zhop).", GH_ParamAccess.item, 5.0);
            pManager.AddNumberParameter("Z Draw", "Zd", "Absolute Z height for pen-to-paper contact.", GH_ParamAccess.item, 0.0);
            pManager.AddTextParameter("Start GCode", "Start", "Custom G-code executed at the start. If empty, G21/G90 and a Z retract are used.", GH_ParamAccess.item, "");
            pManager.AddTextParameter("End GCode", "End", "Custom G-code executed at the end. If empty, the pen travels back to X0 Y0.", GH_ParamAccess.item, "");
            pManager.AddBooleanParameter("Filter Collinear", "Fc", "Enable or disable collinear filtering.", GH_ParamAccess.item, true);
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddTextParameter("G-Code", "G", "List of formatted text strings representing individual G-code blocks.", GH_ParamAccess.list);
            pManager.AddTextParameter("Telemetry", "T", "Human-readable execution stats (distances, estimated time).", GH_ParamAccess.list);
        }

        protected override void BeforeSolveInstance()
        {
            // Never let the export button write the result of an earlier solution.
            m_gCodeLines.Clear();
            base.BeforeSolveInstance();
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            double travelSpeed = 50.0;
            double drawSpeed = 25.0;
            double zLiftSpeed = 10.0;
            double zRetract = 5.0;
            double zDraw = 0.0;
            string startGCode = "";
            string endGCode = "";
            bool filterCollinear = true;

            if (!DA.GetDataTree(0, out GH_Structure<IGH_GeometricGoo> geometryTree)) return;
            DA.GetData(1, ref travelSpeed);
            DA.GetData(2, ref drawSpeed);
            DA.GetData(3, ref zLiftSpeed);
            DA.GetData(4, ref zRetract);
            DA.GetData(5, ref zDraw);
            DA.GetData(6, ref startGCode);
            DA.GetData(7, ref endGCode);
            DA.GetData(8, ref filterCollinear);

            if (travelSpeed <= 0 || drawSpeed <= 0 || zLiftSpeed <= 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Travel, draw and Z-lift speeds must be greater than zero.");
                return;
            }

            // Internal Speed Conversions (mm/s -> mm/min)
            double Ftravel = travelSpeed * 60.0;
            double Fdraw = drawSpeed * 60.0;
            double Fz = zLiftSpeed * 60.0;

            double tolerance = DocumentTolerance();
            double angleTolerance = DocumentAngleTolerance();

            List<string> gCode = new List<string>();
            List<string> telemetry = new List<string>();
            double drawDistance = 0;
            double travelDistance = 0;
            Point3d? penPosition = null; // Unknown until the first move
            int convertedCurves = 0;
            int skippedItems = 0;

            if (!string.IsNullOrWhiteSpace(startGCode))
            {
                gCode.AddRange(startGCode.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
            else
            {
                gCode.Add("G21");
                gCode.Add("G90");
                gCode.Add($"G0 Z{F(zRetract)} F{F(Fz)}");
            }

            foreach (List<IGH_GeometricGoo> branch in geometryTree.Branches)
            {
                foreach (IGH_GeometricGoo geo in branch)
                {
                    if (geo == null) continue;

                    Curve crv = null;
                    Point3d pt = Point3d.Unset;

                    if (geo.CastTo(out pt))
                    {
                        if (penPosition.HasValue) travelDistance += DistanceXY(penPosition.Value, pt);
                        penPosition = pt;

                        gCode.Add($"G0 X{F(pt.X)} Y{F(pt.Y)} F{F(Ftravel)}");
                        gCode.Add($"G1 Z{F(zDraw)} F{F(Fz)}");
                        gCode.Add($"G1 Z{F(zRetract)} F{F(Fz)}");
                        continue;
                    }

                    if (!geo.CastTo(out crv) || crv == null)
                    {
                        skippedItems++;
                        continue;
                    }

                    PolylineCurve polyCrv = crv as PolylineCurve;
                    if (polyCrv == null)
                    {
                        if (crv.TryGetPolyline(out Polyline pl))
                        {
                            polyCrv = new PolylineCurve(pl);
                        }
                        else
                        {
                            // Arcs, NURBS etc.: approximate with a polyline instead of dropping them
                            polyCrv = crv.ToPolyline(tolerance, angleTolerance, 0.0, 0.0);
                            if (polyCrv == null)
                            {
                                skippedItems++;
                                continue;
                            }
                            convertedCurves++;
                        }
                    }

                    Polyline poly = polyCrv.ToPolyline();
                    if (poly == null || poly.Count < 2) continue;

                    // Collinear Filtering Step
                    List<Point3d> filteredPts = new List<Point3d>();
                    if (filterCollinear && poly.Count > 2)
                    {
                        filteredPts.Add(poly[0]);
                        Point3d lastKept = poly[0];

                        for (int i = 1; i < poly.Count - 1; i++)
                        {
                            Point3d p2 = poly[i];
                            Point3d p3 = poly[i + 1];

                            Vector3d v1 = p2 - lastKept;
                            Vector3d v2 = p3 - p2;

                            v1.Z = 0;
                            v2.Z = 0;

                            bool shouldKeep = false;

                            if (v1.Length > 1e-6 && v2.Length > 1e-6)
                            {
                                v1.Unitize();
                                v2.Unitize();

                                double crossMag = Math.Abs((v1.X * v2.Y) - (v1.Y * v2.X));
                                if (crossMag > 0.001)
                                {
                                    shouldKeep = true;
                                }
                            }

                            if (shouldKeep)
                            {
                                filteredPts.Add(p2);
                                lastKept = p2;
                            }
                        }
                        filteredPts.Add(poly[poly.Count - 1]);
                    }
                    else
                    {
                        filteredPts.AddRange(poly);
                    }

                    // Path Generation Loop
                    Point3d start = filteredPts[0];
                    if (penPosition.HasValue) travelDistance += DistanceXY(penPosition.Value, start);

                    gCode.Add($"G0 X{F(start.X)} Y{F(start.Y)} F{F(Ftravel)}");
                    gCode.Add($"G1 Z{F(zDraw)} F{F(Fz)}");

                    for (int j = 1; j < filteredPts.Count; j++)
                    {
                        gCode.Add($"G1 X{F(filteredPts[j].X)} Y{F(filteredPts[j].Y)} F{F(Fdraw)}");
                        drawDistance += DistanceXY(filteredPts[j - 1], filteredPts[j]);
                    }
                    gCode.Add($"G1 Z{F(zRetract)} F{F(Fz)}");
                    penPosition = filteredPts[filteredPts.Count - 1];
                }
            }

            if (!string.IsNullOrWhiteSpace(endGCode))
            {
                gCode.AddRange(endGCode.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
            else
            {
                gCode.Add("G0 X0.000 Y0.000");
                if (penPosition.HasValue) travelDistance += DistanceXY(penPosition.Value, Point3d.Origin);
            }

            double estimatedTimeSec = (drawDistance / drawSpeed) + (travelDistance / travelSpeed);
            telemetry.Add($"Draw Distance: {drawDistance:0.000} mm");
            telemetry.Add($"Travel Distance: {travelDistance:0.000} mm");
            telemetry.Add($"Estimated Time: {estimatedTimeSec:0.0} s (excludes Z moves and acceleration)");

            if (convertedCurves > 0)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{convertedCurves} non-polyline curve(s) were converted to polylines using the document tolerance.");
            if (skippedItems > 0)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"{skippedItems} item(s) were skipped because they are neither points nor curves.");
            if (DA.Iteration > 0)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "The inputs produced several G-code programs; the export button writes the last one.");

            m_gCodeLines = gCode;

            DA.SetDataList(0, gCode);
            DA.SetDataList(1, telemetry);
        }

        /// <summary>G-code numbers always use '.' as decimal separator, whatever the system locale.</summary>
        private static string F(double value) => value.ToString("0.000", CultureInfo.InvariantCulture);

        private static double DistanceXY(Point3d a, Point3d b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            return Math.Sqrt((dx * dx) + (dy * dy));
        }

        public void ExecuteExportDialog()
        {
            if (m_gCodeLines == null || m_gCodeLines.Count == 0)
            {
                return;
            }

            var dialog = new SaveFileDialog();
            dialog.Title = "Select G-Code Destination";
            dialog.Filters.Add(new FileFilter("G-Code File (*.gcode)", ".gcode"));
            dialog.Filters.Add(new FileFilter("NC File (*.nc)", ".nc"));

            var result = dialog.ShowDialog(Rhino.UI.RhinoEtoApp.MainWindow);
            if (result == DialogResult.Ok)
            {
                try
                {
                    using (StreamWriter sw = new StreamWriter(dialog.FileName))
                    {
                        foreach (string line in m_gCodeLines)
                        {
                            sw.WriteLine(line);
                        }
                    }
                    // Show a balloon via Grasshopper component message
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "File successfully written to disk!");
                }
                catch (Exception ex)
                {
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Error saving file: " + ex.Message);
                }
            }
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
            get { return new Guid("6C7EC402-7F19-41C5-856D-66C2B659E704"); }
        }
    }
}
