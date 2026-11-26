using System;
using System.Collections.Generic;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_Fast_Marching_Method : GH_Component
    {
        public Pitta_Fast_Marching_Method()
          : base("Fast Marching Method", "FMM",
              "EXPERIMENTAL: Simulates wave propagation using an image as a speed map.",
              "Pitta", "Experimental")
        {
            Message = "Experimental";
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Bitmap", "Bmp", "Image input (Bitmap) acting as speed map.", GH_ParamAccess.item);
            pManager.AddRectangleParameter("Boundary", "B", "Physical bounds of the simulation", GH_ParamAccess.item);
            pManager.AddNumberParameter("Cell Size", "S", "Grid resolution", GH_ParamAccess.item);
            pManager.AddPointParameter("Seed Points", "Pt", "Origins of FMM waves", GH_ParamAccess.list);
            pManager.AddNumberParameter("Contour Step", "C", "Z-height interval for generating output curves", GH_ParamAccess.item);
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddMeshParameter("Time Mesh", "TM", "Topographic grid mesh where Z = arrival time", GH_ParamAccess.item);
            pManager.AddCurveParameter("Contours", "C", "Extracted isocontours representing the wavefronts", GH_ParamAccess.list);
            pManager.AddPointParameter("Normalized Points", "NP", "Grid points normalized to domain 0.0 to 1.0: X and Y are the position across the grid, Z is the arrival time (0 = seed, 1 = latest arrival)", GH_ParamAccess.list);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            GH_ObjectWrapper imgWrapper = null;
            Rectangle3d boundary = Rectangle3d.Unset;
            double cellSize = 0;
            List<Point3d> seedPoints = new List<Point3d>();
            double contourStep = 0;

            if (!DA.GetData(0, ref imgWrapper)) return;
            if (!DA.GetData(1, ref boundary)) return;
            if (!DA.GetData(2, ref cellSize)) return;
            if (!DA.GetDataList(3, seedPoints)) return;
            if (!DA.GetData(4, ref contourStep)) return;

            if (cellSize <= 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Cell Size must be greater than zero.");
                return;
            }
            if (contourStep <= 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Contour Step must be greater than zero.");
                return;
            }

            var etoBmp = ImagePipelineUtils.ExtractEtoBitmap(imgWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (etoBmp == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Failed to extract image.");
                return;
            }

            // Grid dimensions
            int nx = (int)Math.Ceiling(boundary.Width / cellSize) + 1;
            int ny = (int)Math.Ceiling(boundary.Height / cellSize) + 1;

            if (nx <= 1 || ny <= 1)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Boundary dimensions or Cell Size resulted in an invalid grid.");
                return;
            }

            double startX = boundary.X.Min;
            double startY = boundary.Y.Min;

            // Cost Map (Speeds). The image is locked once and only the grid samples are read.
            double[] speeds = new double[nx * ny];
            using (var pixels = new PixelReader(etoBmp))
            {
                for (int j = 0; j < ny; j++)
                {
                    for (int i = 0; i < nx; i++)
                    {
                        double u = (nx > 1) ? (double)i / (nx - 1) : 0;
                        double v = (ny > 1) ? (double)j / (ny - 1) : 0;

                        int px = (int)(u * (pixels.Width - 1));
                        int py = (int)((1.0 - v) * (pixels.Height - 1)); // Flipped V to avoid mirroring

                        // Clamp to safe indices
                        px = Math.Max(0, Math.Min(pixels.Width - 1, px));
                        py = Math.Max(0, Math.Min(pixels.Height - 1, py));

                        var color = pixels.GetPixel(px, py);
                        double brightness = (color.R + color.G + color.B) / 3.0;

                        // Epsilon for black pixels to avoid infinite arrival times. Raised to 0.1 to lower penalty.
                        double speed = Math.Max(brightness, 0.1);
                        speeds[j * nx + i] = speed;
                    }
                }
            }

            // FMM Initialization
            double[] arrivalTimes = new double[nx * ny];
            byte[] state = new byte[nx * ny]; // 0: Far, 1: Band, 2: Known
            for (int i = 0; i < arrivalTimes.Length; i++)
            {
                arrivalTimes[i] = double.MaxValue;
            }

            MinHeap heap = new MinHeap(nx * ny);

            foreach (var sp in seedPoints)
            {
                if (!sp.IsValid || sp == Point3d.Unset) continue;

                // Project point to rectangle plane to find i, j
                if (!boundary.Plane.RemapToPlaneSpace(sp, out Point3d ptOnPlane)) continue;
                
                int i = (int)Math.Round((ptOnPlane.X - startX) / cellSize);
                int j = (int)Math.Round((ptOnPlane.Y - startY) / cellSize);
                
                if (i >= 0 && i < nx && j >= 0 && j < ny)
                {
                    int index = j * nx + i;
                    if (state[index] != 2)
                    {
                        arrivalTimes[index] = 0.0;
                        state[index] = 1; // Band
                        heap.Push(index, 0.0);
                    }
                }
            }

            if (heap.Count == 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "No seed points were within the grid boundary.");
            }

            int[] dx = { -1, 1, 0, 0 };
            int[] dy = { 0, 0, -1, 1 };

            // FMM Loop
            while (heap.Count > 0)
            {
                var node = heap.Pop();
                int idx = node.Index;
                if (state[idx] == 2) continue; // Already known (stale heap entry)

                state[idx] = 2; // Mark as Known

                int cx = idx % nx;
                int cy = idx / nx;

                for (int dir = 0; dir < 4; dir++)
                {
                    int nx_i = cx + dx[dir];
                    int ny_i = cy + dy[dir];

                    if (nx_i >= 0 && nx_i < nx && ny_i >= 0 && ny_i < ny)
                    {
                        int nIdx = ny_i * nx + nx_i;
                        if (state[nIdx] == 2) continue; // Already known

                        // Compute new arrival time using upwind difference
                        double tX = double.MaxValue;
                        if (nx_i > 0 && state[ny_i * nx + nx_i - 1] == 2) tX = Math.Min(tX, arrivalTimes[ny_i * nx + nx_i - 1]);
                        if (nx_i < nx - 1 && state[ny_i * nx + nx_i + 1] == 2) tX = Math.Min(tX, arrivalTimes[ny_i * nx + nx_i + 1]);

                        double tY = double.MaxValue;
                        if (ny_i > 0 && state[(ny_i - 1) * nx + nx_i] == 2) tY = Math.Min(tY, arrivalTimes[(ny_i - 1) * nx + nx_i]);
                        if (ny_i < ny - 1 && state[(ny_i + 1) * nx + nx_i] == 2) tY = Math.Min(tY, arrivalTimes[(ny_i + 1) * nx + nx_i]);

                        double F = speeds[nIdx];
                        double T = CalculateEikonal(tX, tY, cellSize, F);

                        if (T < arrivalTimes[nIdx])
                        {
                            arrivalTimes[nIdx] = T;
                            if (state[nIdx] == 0)
                            {
                                state[nIdx] = 1;
                            }
                            heap.Push(nIdx, T);
                        }
                    }
                }
            }

            // Min/Max time bounds
            double minTime = double.MaxValue;
            double maxTime = double.MinValue;
            for (int i = 0; i < arrivalTimes.Length; i++)
            {
                if (arrivalTimes[i] != double.MaxValue)
                {
                    if (arrivalTimes[i] < minTime) minTime = arrivalTimes[i];
                    if (arrivalTimes[i] > maxTime) maxTime = arrivalTimes[i];
                }
            }

            if (minTime == double.MaxValue) minTime = 0;
            if (maxTime == double.MinValue) maxTime = 0;

            double timeRange = maxTime - minTime;
            if (timeRange <= 0) timeRange = 1.0; // Prevent divide by zero

            double longestAxis = Math.Max(boundary.Width, boundary.Height);
            double zScale = longestAxis / timeRange;

            // Mesh Construction
            Mesh mesh = new Mesh();
            
            for (int j = 0; j < ny; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int idx = j * nx + i;
                    double t = arrivalTimes[idx];
                    if (t == double.MaxValue) t = maxTime; // Fallback for unreachable cells
                    
                    double scaledZ = (t - minTime) * zScale;
                    
                    double localX = startX + i * cellSize;
                    double localY = startY + j * cellSize;
                    Point3d pt = boundary.Plane.PointAt(localX, localY);
                    pt += boundary.Plane.ZAxis * scaledZ; // Arrival time mapped along boundary plane normal
                    mesh.Vertices.Add(pt);
                }
            }

            for (int j = 0; j < ny - 1; j++)
            {
                for (int i = 0; i < nx - 1; i++)
                {
                    int v0 = j * nx + i;
                    int v1 = v0 + 1;
                    int v2 = v1 + nx;
                    int v3 = v0 + nx;
                    mesh.Faces.AddFace(v0, v1, v2, v3);
                }
            }
            mesh.Normals.ComputeNormals();

            // Contours
            List<Curve> contours = new List<Curve>();
            double zStart = 0;
            double zEnd = longestAxis;
            
            if (mesh.IsValid && zEnd > zStart)
            {
                Point3d contourStart = boundary.Plane.Origin + boundary.Plane.ZAxis * zStart;
                Point3d contourEnd = boundary.Plane.Origin + boundary.Plane.ZAxis * zEnd;

                var contourCurves = Mesh.CreateContourCurves(mesh, contourStart, contourEnd, contourStep, DocumentTolerance());
                if (contourCurves != null)
                {
                    foreach (var c in contourCurves)
                    {
                        var projected = Curve.ProjectToPlane(c, boundary.Plane);
                        if (projected != null)
                        {
                            contours.Add(projected);
                        }
                    }
                }
            }

            // Normalized Points
            List<Point3d> normalizedPts = new List<Point3d>(nx * ny);

            for (int j = 0; j < ny; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int idx = j * nx + i;
                    double t = arrivalTimes[idx];
                    if (t == double.MaxValue) t = maxTime;

                    // Unit-cube coordinates, matching how the speed map samples the image
                    double normX = (double)i / (nx - 1);
                    double normY = (double)j / (ny - 1);
                    double normZ = (t - minTime) / timeRange;
                    normalizedPts.Add(new Point3d(normX, normY, normZ));
                }
            }

            DA.SetData(0, mesh);
            DA.SetDataList(1, contours);
            DA.SetDataList(2, normalizedPts);
        }

        private double CalculateEikonal(double tX, double tY, double h, double F)
        {
            if (tX == double.MaxValue && tY == double.MaxValue) return double.MaxValue;
            if (tX == double.MaxValue) return tY + h / F;
            if (tY == double.MaxValue) return tX + h / F;

            // Sort so tX <= tY
            if (tX > tY)
            {
                double temp = tX;
                tX = tY;
                tY = temp;
            }

            double hF = h / F;
            
            double diff = tX - tY;
            double discriminant = 2.0 * hF * hF - diff * diff;

            if (discriminant >= 0)
            {
                double T = (tX + tY + Math.Sqrt(discriminant)) / 2.0;
                if (T >= tY) // T must be greater than the maximum of tX, tY
                {
                    return T;
                }
            }
            
            // Revert to 1D update
            return tX + hF;
        }

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("FastMarchingMethod"); 

        public override Guid ComponentGuid => new Guid("BF678579-E16A-4435-838F-DBE6139E2F13");

        // Custom MinHeap for FMM
        private class MinHeap
        {
            public struct Node
            {
                public int Index;
                public double Value;
            }

            private Node[] data;
            private int count;

            public MinHeap(int capacity)
            {
                data = new Node[capacity];
                count = 0;
            }

            public int Count => count;

            public void Push(int index, double value)
            {
                if (count == data.Length)
                {
                    Array.Resize(ref data, data.Length * 2);
                }

                int i = count;
                count++;
                
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (data[parent].Value <= value) break;
                    
                    data[i] = data[parent];
                    i = parent;
                }
                data[i] = new Node { Index = index, Value = value };
            }

            public Node Pop()
            {
                if (count == 0) throw new InvalidOperationException("Heap is empty");

                Node root = data[0];
                count--;
                Node last = data[count];

                if (count > 0)
                {
                    int i = 0;
                    while (true)
                    {
                        int left = 2 * i + 1;
                        if (left >= count) break;

                        int right = left + 1;
                        int minChild = (right < count && data[right].Value < data[left].Value) ? right : left;

                        if (last.Value <= data[minChild].Value) break;

                        data[i] = data[minChild];
                        i = minChild;
                    }
                    data[i] = last;
                }

                return root;
            }
        }
    }
}