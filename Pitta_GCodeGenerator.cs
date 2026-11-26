using System;
using System.Collections.Generic;
using System.IO;

using Grasshopper.Kernel;
using Rhino.Geometry;
using Eto.Forms;

namespace Pitta
{
    public class Pitta_GCodeGenerator : GH_Component
    {
        private List<string> m_gCodeLines = new List<string>();

        /// <summary>
        /// Initializes a new instance of the Pitta_GCodeGenerator class.
        /// </summary>
        public Pitta_GCodeGenerator()
          : base("Pitta_GCodeGenerator", "GCode",
              "Generates GCode from polylines",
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
            pManager.AddGeometryParameter("Geometry", "G", "DataTree or List of raw Degree 1 Polylines or Points.", GH_ParamAccess.list);
            pManager.AddNumberParameter("Travel Speed", "St", "Movement speed in mm/s when pen is up (G0).", GH_ParamAccess.item);
            pManager.AddNumberParameter("Draw Speed", "Sd", "Movement speed in mm/s when pen is drawing (G1).", GH_ParamAccess.item);
            pManager.AddNumberParameter("Z-Lift Speed", "Sz", "Vertical plunge/retract speed in mm/s.", GH_ParamAccess.item);
            pManager.AddNumberParameter("Z Retract", "Zr", "Absolute Z height for safe travel clearance (Zhop).", GH_ParamAccess.item);
            pManager.AddNumberParameter("Z Draw", "Zd", "Absolute Z height for pen-to-paper contact.", GH_ParamAccess.item);
            pManager.AddTextParameter("Start GCode", "Start", "Custom G-code executed at the start.", GH_ParamAccess.item, "");
            pManager.AddTextParameter("End GCode", "End", "Custom G-code executed at the end.", GH_ParamAccess.item, "");
            pManager.AddBooleanParameter("Filter Collinear", "Fc", "Enable or disable collinear filtering.", GH_ParamAccess.item, true);
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddTextParameter("G-Code", "G", "List of formatted text strings representing individual G-code blocks.", GH_ParamAccess.list);
            pManager.AddTextParameter("Telemetry", "T", "Human-readable execution stats (Total distance, estimated time).", GH_ParamAccess.list);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        /// <param name="DA">The DA object is used to retrieve from inputs and store in outputs.</param>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            List<Grasshopper.Kernel.Types.IGH_GeometricGoo> geometries = new List<Grasshopper.Kernel.Types.IGH_GeometricGoo>();
            double travelSpeed = 0;
            double drawSpeed = 0;
            double zLiftSpeed = 0;
            double zRetract = 0;
            double zDraw = 0;
            string startGCode = "";
            string endGCode = "";
            bool filterCollinear = true;

            if (!DA.GetDataList(0, geometries)) return;
            if (!DA.GetData(1, ref travelSpeed)) return;
            if (!DA.GetData(2, ref drawSpeed)) return;
            if (!DA.GetData(3, ref zLiftSpeed)) return;
            if (!DA.GetData(4, ref zRetract)) return;
            if (!DA.GetData(5, ref zDraw)) return;
            DA.GetData(6, ref startGCode);
            DA.GetData(7, ref endGCode);
            DA.GetData(8, ref filterCollinear);

            // Internal Speed Conversions
            double Ftravel = travelSpeed * 60.0;
            double Fdraw = drawSpeed * 60.0;
            double Fz = zLiftSpeed * 60.0;

            m_gCodeLines.Clear();
            List<string> telemetry = new List<string>();
            double totalDistance = 0;

            if (!string.IsNullOrWhiteSpace(startGCode))
            {
                m_gCodeLines.AddRange(startGCode.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
            else
            {
                m_gCodeLines.Add("G21");
                m_gCodeLines.Add("G90");
                m_gCodeLines.Add($"G0 Z{zRetract:0.000} F{Fz:0.000}");
            }

            foreach (Grasshopper.Kernel.Types.IGH_GeometricGoo geo in geometries)
            {
                if (geo == null) continue;
                
                Curve crv = null;
                Point3d pt = Point3d.Unset;

                if (geo.CastTo(out pt))
                {
                    m_gCodeLines.Add($"G0 X{pt.X:0.000} Y{pt.Y:0.000} F{Ftravel:0.000}");
                    m_gCodeLines.Add($"G1 Z{zDraw:0.000} F{Fz:0.000}");
                    m_gCodeLines.Add($"G1 Z{zRetract:0.000} F{Fz:0.000}");
                    continue;
                }
                else if (geo.CastTo(out crv) && crv != null)
                {
                    PolylineCurve polyCrv = crv as PolylineCurve;
                    if (polyCrv == null)
                    {
                        if (crv.TryGetPolyline(out Polyline pl))
                        {
                            polyCrv = new PolylineCurve(pl);
                        }
                        else
                        {
                            continue;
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
                    double startX = filteredPts[0].X;
                    double startY = filteredPts[0].Y;

                    m_gCodeLines.Add($"G0 X{startX:0.000} Y{startY:0.000} F{Ftravel:0.000}");
                    m_gCodeLines.Add($"G1 Z{zDraw:0.000} F{Fz:0.000}");

                    for (int j = 1; j < filteredPts.Count; j++)
                    {
                        double Xj = filteredPts[j].X;
                        double Yj = filteredPts[j].Y;
                        m_gCodeLines.Add($"G1 X{Xj:0.000} Y{Yj:0.000} F{Fdraw:0.000}");
                        totalDistance += filteredPts[j].DistanceTo(filteredPts[j - 1]);
                    }
                    m_gCodeLines.Add($"G1 Z{zRetract:0.000} F{Fz:0.000}");
                }
            }

            if (!string.IsNullOrWhiteSpace(endGCode))
            {
                m_gCodeLines.AddRange(endGCode.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
            else
            {
                m_gCodeLines.Add("G0 X0.000 Y0.000");
            }

            telemetry.Add($"Total Distance: {totalDistance:0.000} mm");
            if (drawSpeed > 0)
            {
                double estimatedTimeSec = totalDistance / drawSpeed;
                telemetry.Add($"Estimated Time: {estimatedTimeSec:0.000} s");
            }

            DA.SetDataList(0, m_gCodeLines);
            DA.SetDataList(1, telemetry);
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