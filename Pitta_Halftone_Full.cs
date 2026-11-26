using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;
using Rhino.UI;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Pitta
{
    public class Pitta_Halftone_Full : GH_Component
    {
        public Pitta_Halftone_Full()
          : base("Halftone", "HalftoneFull",
              "Create Halftone Geometry from an image",
              "Pitta", "Halftone")
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Boolean Input to run the component", GH_ParamAccess.item);
            pManager.AddGenericParameter("Bitmap", "Bmp", "The image to sample", GH_ParamAccess.item);
            pManager.AddRectangleParameter("Boundary", "B", "The boundary for the halftone", GH_ParamAccess.item);
            pManager.AddColourParameter("Palette", "Plt", "The colour palette", GH_ParamAccess.list);
            pManager.AddNumberParameter("ResolutionFactor", "R", "Resolution factor", GH_ParamAccess.item);
            pManager.AddIntegerParameter("CellType", "CT", "0=Circle, 1=Hexagon, 2=Square", GH_ParamAccess.item);
            pManager.AddBooleanParameter("Invert", "I", "Invert radius mapping", GH_ParamAccess.item);
            pManager.AddNumberParameter("ScaleFactor", "Sc", "Scale factor for cell size", GH_ParamAccess.item);
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddCurveParameter("Geometry", "Geo", "Filtered Geometry", GH_ParamAccess.list);
            pManager.AddColourParameter("Colors", "Col", "Unfiltered Colors", GH_ParamAccess.list);
            pManager.AddIntegerParameter("ColorIndices", "Ind", "Unfiltered Color Indices", GH_ParamAccess.list);
            pManager.AddPointParameter("Centers", "Cen", "Unfiltered Centers", GH_ParamAccess.list);
            pManager.AddNumberParameter("Radii", "Rad", "Unfiltered Radii", GH_ParamAccess.list);
            pManager.AddRectangleParameter("BoundaryFrame", "Bounds", "Adjusted Boundary", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            bool run = false;
            GH_ObjectWrapper imageWrapper = null;
            Rectangle3d boundary = Rectangle3d.Unset;
            List<System.Drawing.Color> sysPalette = new List<System.Drawing.Color>();
            double resolutionFactor = 0.0;
            int cellType = 0;
            bool invert = false;
            double scaleFactor = 1.0;

            if (!DA.GetData(0, ref run) || !run) return;
            if (!DA.GetData(1, ref imageWrapper)) return;
            if (!DA.GetData(2, ref boundary)) return;
            DA.GetDataList(3, sysPalette);
            if (!DA.GetData(4, ref resolutionFactor)) return;
            if (!DA.GetData(5, ref cellType)) return;
            if (!DA.GetData(6, ref invert)) return;
            if (!DA.GetData(7, ref scaleFactor)) return;

            if (!boundary.IsValid || resolutionFactor <= 0.001) 
                return;

            Eto.Drawing.Bitmap inputBmp = ImagePipelineUtils.ExtractEtoBitmap(imageWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (inputBmp == null) return;

            if (sysPalette == null || sysPalette.Count == 0)
            {
                sysPalette = new List<System.Drawing.Color> { System.Drawing.Color.Black, System.Drawing.Color.White };
            }

            int w = inputBmp.Width;
            int h = inputBmp.Height;

            double aspectRatio = (double)h / (double)w;
            double targetHeight = boundary.Width * aspectRatio;
            
            Plane plane = boundary.Plane;
            Rectangle3d adjustedBoundary = new Rectangle3d(plane, boundary.X, new Interval(boundary.Y.Min, boundary.Y.Min + targetHeight));
            
            int resolutionX = (int)Math.Max(1, w * resolutionFactor);
            double dx = adjustedBoundary.Width / resolutionX;
            double dy = 0;
            int resolutionY = 0;

            if (cellType == 1)
            {
                dy = dx * (Math.Sqrt(3.0) / 2.0);
                resolutionY = (int)Math.Ceiling(adjustedBoundary.Height / dy) + 1; 
            }
            else
            {
                resolutionY = (int)Math.Max(1, h * resolutionFactor);
                dy = adjustedBoundary.Height / resolutionY;
            }

            int totalCells = resolutionX * resolutionY;

            // Cache pixel colors
            System.Drawing.Color[,] pixelColors = new System.Drawing.Color[w, h];
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    var pc = inputBmp.GetPixel(x, y);
                    pixelColors[x, y] = System.Drawing.Color.FromArgb((int)(pc.A * 255), (int)(pc.R * 255), (int)(pc.G * 255), (int)(pc.B * 255));
                }
            }

            Curve[] outCurves = new Curve[totalCells];
            System.Drawing.Color[] outColors = new System.Drawing.Color[totalCells];
            int[] outIndices = new int[totalCells]; 
            Point3d[] outCenters = new Point3d[totalCells]; 
            double[] outRadii = new double[totalCells];     
            
            Point3d corner = adjustedBoundary.Corner(0);
            if (scaleFactor <= 0.0) scaleFactor = 1.0;
            
            System.Drawing.Color[] paletteArray = sysPalette.ToArray();

            System.Threading.Tasks.Parallel.For(0, resolutionX, i => 
            {
                for (int j = 0; j < resolutionY; j++)
                {
                    int index = i * resolutionY + j;

                    double cx = corner.X + (i * dx) + (dx * 0.5);
                    double cy = corner.Y + (j * dy) + (dy * 0.5);

                    if (cellType == 1 && j % 2 != 0) cx += dx * 0.5;

                    double u = (cx - corner.X) / adjustedBoundary.Width;
                    double v = 1.0 - ((cy - corner.Y) / adjustedBoundary.Height); 

                    int px = Math.Max(0, Math.Min((int)(u * (w - 1)), w - 1));
                    int py = Math.Max(0, Math.Min((int)(v * (h - 1)), h - 1));

                    System.Drawing.Color srcColor = pixelColors[px, py];
                    
                    int bestIndex = 0;
                    System.Drawing.Color bestColor = paletteArray[0];
                    int minSub = int.MaxValue;
                    
                    for (int p = 0; p < paletteArray.Length; p++)
                    {
                        System.Drawing.Color pc = paletteArray[p];
                        int dr = srcColor.R - pc.R;
                        int dg = srcColor.G - pc.G;
                        int db = srcColor.B - pc.B;
                        
                        int dist = (dr * dr) + (dg * dg) + (db * db);
                        
                        if (dist < minSub)
                        {
                            minSub = dist;
                            bestColor = pc;
                            bestIndex = p; 
                        }
                    }

                    float b = srcColor.GetBrightness();
                    
                    double maxRadius = 0;
                    if (cellType == 1) {
                        maxRadius = (dx / Math.Sqrt(3.0)) * scaleFactor; 
                    } else {
                        maxRadius = (Math.Min(dx, dy) * 0.5) * scaleFactor; 
                    }

                    double radius = invert ? maxRadius * (1.0 - b) : maxRadius * b; 

                    outColors[index] = bestColor;
                    outIndices[index] = bestIndex; 
                    outCenters[index] = new Point3d(cx, cy, corner.Z);
                    outRadii[index] = radius;

                    if (radius > 0.001)
                    {
                        Plane cellPlane = new Plane(outCenters[index], plane.Normal);

                        switch(cellType)
                        {
                            case 0:
                                outCurves[index] = new Circle(cellPlane, radius).ToNurbsCurve();
                                break;

                            case 1:
                                Polyline hex = new Polyline();
                                for (int k = 0; k <= 6; k++)
                                {
                                    double angle = k * (Math.PI / 3.0) + (Math.PI / 6.0);
                                    hex.Add(cx + Math.Cos(angle) * radius, cy + Math.Sin(angle) * radius, corner.Z);
                                }
                                outCurves[index] = hex.ToNurbsCurve();
                                break;

                            case 2:
                                outCurves[index] = new Rectangle3d(cellPlane, new Interval(-radius, radius), new Interval(-radius, radius)).ToNurbsCurve();
                                break;

                        }
                    }
                }
            });

            var finalCurves = new List<Curve>();
            for (int i = 0; i < totalCells; i++)
            {
                if (outCurves[i] != null)
                {
                    finalCurves.Add(outCurves[i]);
                }
            }

            DA.SetDataList(0, finalCurves);
            DA.SetDataList(1, outColors);
            DA.SetDataList(2, outIndices);
            DA.SetDataList(3, outCenters);
            DA.SetDataList(4, outRadii);
            DA.SetData(5, adjustedBoundary);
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
