using System;
using System.Collections.Generic;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_Dither_to_Plot : GH_Component
    {
        public Pitta_Dither_to_Plot()
          : base("Dither to Plot", "Dither2Plot",
              "Converts a dithered image into plot lines for a chisel pen.",
              "Pitta", "Plotting")
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Boolean Input to run the component", GH_ParamAccess.item, false);
            pManager.AddGenericParameter("Bitmap", "Bmp", "The dithered image to process", GH_ParamAccess.item);
            pManager.AddPlaneParameter("Origin", "O", "The starting plane for the plot (bottom-left corner)", GH_ParamAccess.item, Plane.WorldXY);
            pManager.AddNumberParameter("PixelSize", "Sz", "The physical width of a single pixel (e.g. 1.0)", GH_ParamAccess.item, 1.0);
            pManager.AddVectorParameter("LineDirection", "Dir", "The direction of the drawn line (will be scaled to PixelSize)", GH_ParamAccess.item, Vector3d.XAxis);
            pManager.AddColourParameter("ExcludeColors", "ExC", "List of colors to skip plotting (e.g. White)", GH_ParamAccess.list);
            pManager[5].Optional = true;
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddLineParameter("Lines", "Lines", "The generated lines representing pixels", GH_ParamAccess.list);
            pManager.AddColourParameter("Colors", "Col", "The color of each generated line", GH_ParamAccess.list);
            pManager.AddPointParameter("Centers", "Cen", "The center point of each pixel", GH_ParamAccess.list);
            pManager.AddRectangleParameter("Bounds", "Bounds", "The overall boundary of the plotted image", GH_ParamAccess.item);
            pManager.AddIntegerParameter("ColorIndices", "ColIdx", "The index of the color for each generated line", GH_ParamAccess.list);
            pManager.AddColourParameter("UniqueColors", "UCol", "The unique colors corresponding to the color indices", GH_ParamAccess.list);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            bool run = false;
            GH_ObjectWrapper imageWrapper = null;
            Plane origin = Plane.WorldXY;
            double pixelSize = 1.0;
            Vector3d direction = Vector3d.XAxis;
            List<System.Drawing.Color> excludeColors = new List<System.Drawing.Color>();

            DA.GetData(0, ref run);
            if (!run)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Set Run to true to generate plot lines.");
                return;
            }
            if (!DA.GetData(1, ref imageWrapper)) return;
            DA.GetData(2, ref origin);
            DA.GetData(3, ref pixelSize);
            DA.GetData(4, ref direction);
            DA.GetDataList(5, excludeColors);

            if (pixelSize <= 0.0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "PixelSize must be greater than 0.");
                return;
            }

            Eto.Drawing.Bitmap inputBmp = ImagePipelineUtils.ExtractEtoBitmap(imageWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (inputBmp == null) return;

            int w = inputBmp.Width;
            int h = inputBmp.Height;

            if (direction.IsTiny(1e-12))
            {
                direction = Vector3d.XAxis;
            }
            direction.Unitize();
            direction *= (pixelSize * 0.5);

            List<Line> outLines = new List<Line>();
            List<System.Drawing.Color> outColors = new List<System.Drawing.Color>();
            List<Point3d> outCenters = new List<Point3d>();
            List<int> outColorIndices = new List<int>();
            Dictionary<int, int> colorMap = new Dictionary<int, int>();
            List<System.Drawing.Color> uniqueColors = new List<System.Drawing.Color>();

            // Read all pixels in one locked pass (Bitmap.GetPixel would lock the image per pixel)
            System.Drawing.Color[,] pixelColors = new System.Drawing.Color[w, h];
            using (var pixels = new PixelReader(inputBmp))
            {
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        pixelColors[x, y] = pixels.GetSystemColor(x, y);
                    }
                }
            }

            HashSet<int> excludeArgb = new HashSet<int>();
            foreach (var col in excludeColors)
            {
                excludeArgb.Add(col.ToArgb());
            }

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    System.Drawing.Color col = pixelColors[x, y];
                    int argb = col.ToArgb();
                    
                    if (excludeArgb.Contains(argb))
                        continue;

                    if (!colorMap.TryGetValue(argb, out int colorIndex))
                    {
                        colorIndex = uniqueColors.Count;
                        colorMap[argb] = colorIndex;
                        uniqueColors.Add(col);
                    }
                        
                    double cx = (x + 0.5) * pixelSize;
                    double cy = ((h - 1 - y) + 0.5) * pixelSize;

                    Point3d center = origin.PointAt(cx, cy);

                    Point3d p1 = center - direction;
                    Point3d p2 = center + direction;
                    
                    outLines.Add(new Line(p1, p2));
                    outColors.Add(col);
                    outCenters.Add(center);
                    outColorIndices.Add(colorIndex);
                }
            }

            double width = w * pixelSize;
            double height = h * pixelSize;
            Rectangle3d bounds = new Rectangle3d(origin, width, height);

            DA.SetDataList(0, outLines);
            DA.SetDataList(1, outColors);
            DA.SetDataList(2, outCenters);
            DA.SetData(3, bounds);
            DA.SetDataList(4, outColorIndices);
            DA.SetDataList(5, uniqueColors);
        }

        protected override System.Drawing.Bitmap Icon
        {
            get
            {
                return null;
            }
        }

        public override Guid ComponentGuid
        {
            get { return new Guid("EE4C590E-69C8-4CD0-872D-B8274B7B7876"); }
        }
    }
}