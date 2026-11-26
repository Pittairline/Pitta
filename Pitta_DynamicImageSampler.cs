using System;
using System.Collections.Generic;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_DynamicImageSampler : GH_Component
    {
        private object m_cachedWrapper;
        private byte[] m_cachedPixels;
        private int m_cachedW;
        private int m_cachedH;
        private int m_cachedStride;

        /// <summary>
        /// Initializes a new instance of the Pitta_DynamicImageSampler class.
        /// </summary>
        public Pitta_DynamicImageSampler()
          : base("Dynamic Image Sampler", "Sampler",
              "Dynamically samples an input image based on Point3d coordinates and custom domains.",
              "Pitta", "Image Processing")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Bitmap", "Bmp", "Eto or System.Drawing Bitmap", GH_ParamAccess.item);
            pManager.AddPointParameter("Points", "Pt", "Coordinates to sample", GH_ParamAccess.list);
            pManager.AddIntervalParameter("X Domain", "X", "Mapping domain for image width", GH_ParamAccess.item, new Rhino.Geometry.Interval(0.0, 1.0));
            pManager.AddIntervalParameter("Y Domain", "Y", "Mapping domain for image height", GH_ParamAccess.item, new Rhino.Geometry.Interval(0.0, 1.0));
            pManager.AddIntegerParameter("Channel", "C", "0=RGB, 1=R, 2=G, 3=B, 4=RGBA, 5=A, 6=Monochrome. Right-click for options", GH_ParamAccess.item, 0);
            pManager.AddIntegerParameter("Filter", "F", "0=None, 1=Bilinear, 2=Bicubic. Right-click for options", GH_ParamAccess.item, 2);

            pManager[4].Optional = true;
            pManager[5].Optional = true;

            var channel = (Param_Integer)pManager[4];
            foreach (SamplingChannel c in Enum.GetValues(typeof(SamplingChannel)))
                channel.AddNamedValue(c.ToString(), (int)c);

            var filter = (Param_Integer)pManager[5];
            foreach (SamplingFilter f in Enum.GetValues(typeof(SamplingFilter)))
                filter.AddNamedValue(f.ToString(), (int)f);
        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Values", "V", "Sampled values (GH_Colour or double)", GH_ParamAccess.list);
        }

        /// <summary>
        /// This is the method that actually does the work.
        /// </summary>
        protected override void SolveInstance(IGH_DataAccess DA)
        {
            Grasshopper.Kernel.Types.GH_ObjectWrapper wrapper = null;
            if (!DA.GetData(0, ref wrapper)) return;

            List<Point3d> pts = new List<Point3d>();
            if (!DA.GetDataList(1, pts)) return;

            Interval xDom = new Interval(0.0, 1.0);
            DA.GetData(2, ref xDom);

            Interval yDom = new Interval(0.0, 1.0);
            DA.GetData(3, ref yDom);

            int channelInt = 0;
            DA.GetData(4, ref channelInt);
            SamplingChannel channel = (SamplingChannel)channelInt;

            int filterInt = 2;
            DA.GetData(5, ref filterInt);
            SamplingFilter filter = (SamplingFilter)filterInt;

            if (!Enum.IsDefined(typeof(SamplingChannel), channel))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Channel must be between 0 and 6.");
                return;
            }
            if (!Enum.IsDefined(typeof(SamplingFilter), filter))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Filter must be 0 (None), 1 (Bilinear) or 2 (Bicubic).");
                return;
            }
            if (Math.Abs(xDom.Length) < 1e-12 || Math.Abs(yDom.Length) < 1e-12)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "X and Y domains must not have zero length.");
                return;
            }

            var etoBmp = ImagePipelineUtils.ExtractEtoBitmap(wrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (etoBmp == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Invalid image format.");
                return;
            }

            if (m_cachedWrapper != wrapper.Value || m_cachedPixels == null)
            {
                m_cachedWrapper = wrapper.Value;

                // Convert to 32bpp Eto.Drawing.Bitmap to ensure uniform BGRA pixel layout for fast native array sampling
                using (Eto.Drawing.Bitmap samplingBmp = new Eto.Drawing.Bitmap(etoBmp.Width, etoBmp.Height, Eto.Drawing.PixelFormat.Format32bppRgba))
                {
                    using (var g = new Eto.Drawing.Graphics(samplingBmp))
                    {
                        g.DrawImage(etoBmp, 0, 0);
                    }

                    m_cachedW = samplingBmp.Width;
                    m_cachedH = samplingBmp.Height;

                    using (var bmpData = samplingBmp.Lock())
                    {
                        m_cachedStride = bmpData.ScanWidth;
                        int bytes = m_cachedStride * m_cachedH;
                        m_cachedPixels = new byte[bytes];
                        System.Runtime.InteropServices.Marshal.Copy(bmpData.Data, m_cachedPixels, 0, bytes);
                    }
                }
            }

            List<object> values = new List<object>(pts.Count);

            int w = m_cachedW;
            int h = m_cachedH;
            int stride = m_cachedStride;
            byte[] srcValues = m_cachedPixels;

            foreach (var pt in pts)
            {
                double nx = (pt.X - xDom.T0) / xDom.Length;
                double ny = (pt.Y - yDom.T0) / yDom.Length;

                double px = nx * (w - 1);
                // Flip Y coordinate mapping so origin represents standard Cartesian bottom
                double py = (1.0 - ny) * (h - 1);

                px = Math.Max(0, Math.Min(w - 1, px));
                py = Math.Max(0, Math.Min(h - 1, py));

                Eto.Drawing.Color c = SampleColor(srcValues, stride, px, py, w, h, filter);
                values.Add(ExtractChannel(c, channel));
            }

            DA.SetDataList(0, values);
        }

        private Eto.Drawing.Color GetEtoPixel(byte[] data, int stride, int x, int y)
        {
            int index = (y * stride) + (x * 4);
            float b = data[index] / 255f;
            float g = data[index + 1] / 255f;
            float r = data[index + 2] / 255f;
            float a = data[index + 3] / 255f;
            return new Eto.Drawing.Color(r, g, b, a);
        }

        private Eto.Drawing.Color SampleColor(byte[] data, int stride, double x, double y, int w, int h, SamplingFilter filter)
        {
            if (filter == SamplingFilter.None)
            {
                return GetEtoPixel(data, stride, (int)Math.Round(x), (int)Math.Round(y));
            }
            else if (filter == SamplingFilter.Bilinear)
            {
                int x1 = (int)Math.Floor(x);
                int y1 = (int)Math.Floor(y);
                int x2 = Math.Min(w - 1, x1 + 1);
                int y2 = Math.Min(h - 1, y1 + 1);

                double tx = x - x1;
                double ty = y - y1;

                var c00 = GetEtoPixel(data, stride, x1, y1);
                var c10 = GetEtoPixel(data, stride, x2, y1);
                var c01 = GetEtoPixel(data, stride, x1, y2);
                var c11 = GetEtoPixel(data, stride, x2, y2);

                float r = (float)Lerp(Lerp(c00.R, c10.R, tx), Lerp(c01.R, c11.R, tx), ty);
                float g = (float)Lerp(Lerp(c00.G, c10.G, tx), Lerp(c01.G, c11.G, tx), ty);
                float b = (float)Lerp(Lerp(c00.B, c10.B, tx), Lerp(c01.B, c11.B, tx), ty);
                float a = (float)Lerp(Lerp(c00.A, c10.A, tx), Lerp(c01.A, c11.A, tx), ty);

                return new Eto.Drawing.Color(r, g, b, a);
            }
            else // Bicubic
            {
                int ix = (int)Math.Floor(x);
                int iy = (int)Math.Floor(y);
                double tx = x - ix;
                double ty = y - iy;

                double[] r = new double[4];
                double[] g = new double[4];
                double[] b = new double[4];
                double[] a = new double[4];

                for (int j = -1; j <= 2; j++)
                {
                    int py = Math.Max(0, Math.Min(h - 1, iy + j));
                    Eto.Drawing.Color[] row = new Eto.Drawing.Color[4];
                    for (int i = -1; i <= 2; i++)
                    {
                        int px = Math.Max(0, Math.Min(w - 1, ix + i));
                        row[i + 1] = GetEtoPixel(data, stride, px, py);
                    }

                    r[j + 1] = Cubic(row[0].R, row[1].R, row[2].R, row[3].R, tx);
                    g[j + 1] = Cubic(row[0].G, row[1].G, row[2].G, row[3].G, tx);
                    b[j + 1] = Cubic(row[0].B, row[1].B, row[2].B, row[3].B, tx);
                    a[j + 1] = Cubic(row[0].A, row[1].A, row[2].A, row[3].A, tx);
                }

                float finalR = (float)Math.Max(0, Math.Min(1.0, Cubic(r[0], r[1], r[2], r[3], ty)));
                float finalG = (float)Math.Max(0, Math.Min(1.0, Cubic(g[0], g[1], g[2], g[3], ty)));
                float finalB = (float)Math.Max(0, Math.Min(1.0, Cubic(b[0], b[1], b[2], b[3], ty)));
                float finalA = (float)Math.Max(0, Math.Min(1.0, Cubic(a[0], a[1], a[2], a[3], ty)));

                return new Eto.Drawing.Color(finalR, finalG, finalB, finalA);
            }
        }

        private double Lerp(double a, double b, double t) => a + (b - a) * t;

        private double Cubic(double v0, double v1, double v2, double v3, double x)
        {
            return v1 + 0.5 * x * (v2 - v0 + x * (2.0 * v0 - 5.0 * v1 + 4.0 * v2 - v3 + x * (3.0 * (v1 - v2) + v3 - v0)));
        }

        private object ExtractChannel(Eto.Drawing.Color c, SamplingChannel channel)
        {
            int r = (int)Math.Max(0, Math.Min(255, Math.Round(c.R * 255)));
            int g = (int)Math.Max(0, Math.Min(255, Math.Round(c.G * 255)));
            int b = (int)Math.Max(0, Math.Min(255, Math.Round(c.B * 255)));
            int a = (int)Math.Max(0, Math.Min(255, Math.Round(c.A * 255)));

            switch (channel)
            {
                case SamplingChannel.RGB:
                    return new Grasshopper.Kernel.Types.GH_Colour(System.Drawing.Color.FromArgb(255, r, g, b));
                case SamplingChannel.RGBA:
                    return new Grasshopper.Kernel.Types.GH_Colour(System.Drawing.Color.FromArgb(a, r, g, b));
                case SamplingChannel.R:
                    return (double)c.R;
                case SamplingChannel.G:
                    return (double)c.G;
                case SamplingChannel.B:
                    return (double)c.B;
                case SamplingChannel.A:
                    return (double)c.A;
                case SamplingChannel.Monochrome:
                    return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B);
                default:
                    return new Grasshopper.Kernel.Types.GH_Colour(System.Drawing.Color.FromArgb(a, r, g, b));
            }
        }

        /// <summary>
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon
        {
            get { return null; }
        }

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("FB5C2C2D-36D3-4628-B5E2-3E30F67B389C"); }
        }
    }
}

