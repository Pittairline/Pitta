using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace Pitta
{
    /// <summary>
    /// Shared implementation of the Halftone and Halftone Filtered components.
    /// Both register the same inputs and run the same computation; they only differ in what they output.
    /// </summary>
    public abstract class HalftoneComponentBase : GH_Component
    {
        protected const int CellCircle = 0;
        protected const int CellHexagon = 1;
        protected const int CellSquare = 2;

        protected HalftoneComponentBase(string name, string nickname, string description)
            : base(name, nickname, description, "Pitta", "Halftone")
        {
        }

        /// <summary>One entry per halftone cell. Curves[i] is null where the cell is too small to draw.</summary>
        protected sealed class Result
        {
            public Curve[] Curves;
            public System.Drawing.Color[] Colors;
            public int[] ColorIndices;
            public Point3d[] Centers;
            public double[] Radii;
            public Rectangle3d Boundary;
        }

        protected override void RegisterInputParams(GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Set to true to run the component", GH_ParamAccess.item, false); // 0
            pManager.AddGenericParameter("Bitmap", "Bmp", "The image to sample (Eto or System.Drawing bitmap)", GH_ParamAccess.item); // 1
            pManager.AddRectangleParameter("Boundary", "B", "The boundary for the halftone. Its height is adjusted to the image aspect ratio; the rectangle's plane orients the result", GH_ParamAccess.item); // 2
            pManager.AddColourParameter("Palette", "Plt", "The colour palette. If omitted, black and white is used", GH_ParamAccess.list); // 3
            pManager.AddNumberParameter("ResolutionFactor", "R", "Cells per image pixel along the width: 0.1 = one cell per 10 pixels", GH_ParamAccess.item, 0.1); // 4
            pManager.AddIntegerParameter("CellType", "CT", "0 = Circle, 1 = Hexagon, 2 = Square. Right-click for options", GH_ParamAccess.item, CellCircle); // 5
            pManager.AddBooleanParameter("Invert", "I", "Invert radius mapping", GH_ParamAccess.item, false); // 6
            pManager.AddNumberParameter("ScaleFactor", "Sc", "Scale factor for cell size", GH_ParamAccess.item, 1.0); // 7

            pManager[3].Optional = true;

            var cellType = (Param_Integer)pManager[5];
            cellType.AddNamedValue("Circle", CellCircle);
            cellType.AddNamedValue("Hexagon", CellHexagon);
            cellType.AddNamedValue("Square", CellSquare);
        }

        /// <summary>Reads the inputs, reports problems on the component and computes the halftone. Returns null if nothing should be output.</summary>
        protected Result ComputeFromInputs(IGH_DataAccess DA)
        {
            GH_Component component = this;
            bool run = false;
            GH_ObjectWrapper imageWrapper = null;
            Rectangle3d boundary = Rectangle3d.Unset;
            List<System.Drawing.Color> sysPalette = new List<System.Drawing.Color>();
            double resolutionFactor = 0.1;
            int cellType = CellCircle;
            bool invert = false;
            double scaleFactor = 1.0;

            DA.GetData(0, ref run);
            if (!run)
            {
                component.AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Set Run to true to compute the halftone.");
                return null;
            }
            if (!DA.GetData(1, ref imageWrapper)) return null;
            if (!DA.GetData(2, ref boundary)) return null;
            DA.GetDataList(3, sysPalette);
            DA.GetData(4, ref resolutionFactor);
            DA.GetData(5, ref cellType);
            DA.GetData(6, ref invert);
            DA.GetData(7, ref scaleFactor);

            if (!boundary.IsValid || boundary.Width <= 0)
            {
                component.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Boundary is not a valid rectangle.");
                return null;
            }
            if (resolutionFactor <= 0.001)
            {
                component.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "ResolutionFactor must be greater than 0.001.");
                return null;
            }
            if (cellType < CellCircle || cellType > CellSquare)
            {
                component.AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "CellType must be 0 (Circle), 1 (Hexagon) or 2 (Square).");
                return null;
            }

            Eto.Drawing.Bitmap inputBmp = ImagePipelineUtils.ExtractEtoBitmap(imageWrapper, msg => component.AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (inputBmp == null) return null;

            if (sysPalette == null || sysPalette.Count == 0)
            {
                sysPalette = new List<System.Drawing.Color> { System.Drawing.Color.Black, System.Drawing.Color.White };
            }

            if (scaleFactor <= 0.0) scaleFactor = 1.0;

            return Compute(inputBmp, boundary, sysPalette.ToArray(), resolutionFactor, cellType, invert, scaleFactor);
        }

        private static Result Compute(Eto.Drawing.Bitmap inputBmp, Rectangle3d boundary, System.Drawing.Color[] paletteArray,
            double resolutionFactor, int cellType, bool invert, double scaleFactor)
        {
            int w = inputBmp.Width;
            int h = inputBmp.Height;

            // Work in the boundary's own plane coordinates so rotated / tilted rectangles are respected.
            Plane plane = boundary.Plane;
            Interval xInterval = boundary.X;
            xInterval.MakeIncreasing();
            Interval yInterval = boundary.Y;
            yInterval.MakeIncreasing();

            double width = xInterval.Length;
            double height = width * ((double)h / (double)w);
            double x0 = xInterval.Min;
            double y0 = yInterval.Min;

            Rectangle3d adjustedBoundary = new Rectangle3d(plane, xInterval, new Interval(y0, y0 + height));

            int resolutionX = (int)Math.Max(1, w * resolutionFactor);
            double dx = width / resolutionX;
            double dy;
            int resolutionY;

            if (cellType == CellHexagon)
            {
                dy = dx * (Math.Sqrt(3.0) / 2.0);
                resolutionY = (int)Math.Ceiling(height / dy) + 1;
            }
            else
            {
                resolutionY = (int)Math.Max(1, h * resolutionFactor);
                dy = height / resolutionY;
            }

            int totalCells = resolutionX * resolutionY;

            // Cell centre in plane coordinates
            void CellCenter(int i, int j, out double lx, out double ly)
            {
                lx = x0 + (i * dx) + (dx * 0.5);
                ly = y0 + (j * dy) + (dy * 0.5);
                if (cellType == CellHexagon && j % 2 != 0) lx += dx * 0.5;
            }

            // Sample the image once per cell. This runs sequentially because the pixel reader is
            // not thread-safe, and only reads the pixels that are actually used.
            System.Drawing.Color[] cellSourceColors = new System.Drawing.Color[totalCells];
            using (var pixels = new PixelReader(inputBmp))
            {
                for (int i = 0; i < resolutionX; i++)
                {
                    for (int j = 0; j < resolutionY; j++)
                    {
                        CellCenter(i, j, out double lx, out double ly);

                        double u = (lx - x0) / width;
                        double v = 1.0 - ((ly - y0) / height);

                        int px = Math.Max(0, Math.Min((int)(u * (w - 1)), w - 1));
                        int py = Math.Max(0, Math.Min((int)(v * (h - 1)), h - 1));

                        cellSourceColors[i * resolutionY + j] = pixels.GetSystemColor(px, py);
                    }
                }
            }

            var result = new Result
            {
                Curves = new Curve[totalCells],
                Colors = new System.Drawing.Color[totalCells],
                ColorIndices = new int[totalCells],
                Centers = new Point3d[totalCells],
                Radii = new double[totalCells],
                Boundary = adjustedBoundary,
            };

            Parallel.For(0, resolutionX, i =>
            {
                for (int j = 0; j < resolutionY; j++)
                {
                    int index = i * resolutionY + j;

                    CellCenter(i, j, out double lx, out double ly);
                    System.Drawing.Color srcColor = cellSourceColors[index];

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

                    double maxRadius = cellType == CellHexagon
                        ? (dx / Math.Sqrt(3.0)) * scaleFactor
                        : (Math.Min(dx, dy) * 0.5) * scaleFactor;

                    double radius = invert ? maxRadius * (1.0 - b) : maxRadius * b;

                    Point3d center = plane.PointAt(lx, ly);

                    result.Colors[index] = bestColor;
                    result.ColorIndices[index] = bestIndex;
                    result.Centers[index] = center;
                    result.Radii[index] = radius;

                    if (radius > 0.001)
                    {
                        // Cell plane keeps the boundary's orientation (matters for squares and hexagons)
                        Plane cellPlane = new Plane(center, plane.XAxis, plane.YAxis);

                        switch (cellType)
                        {
                            case CellCircle:
                                result.Curves[index] = new Circle(cellPlane, radius).ToNurbsCurve();
                                break;

                            case CellHexagon:
                                Polyline hex = new Polyline(7);
                                for (int k = 0; k <= 6; k++)
                                {
                                    double angle = k * (Math.PI / 3.0) + (Math.PI / 6.0);
                                    hex.Add(cellPlane.PointAt(Math.Cos(angle) * radius, Math.Sin(angle) * radius));
                                }
                                result.Curves[index] = hex.ToNurbsCurve();
                                break;

                            case CellSquare:
                                result.Curves[index] = new Rectangle3d(cellPlane, new Interval(-radius, radius), new Interval(-radius, radius)).ToNurbsCurve();
                                break;
                        }
                    }
                }
            });

            return result;
        }
    }
}
