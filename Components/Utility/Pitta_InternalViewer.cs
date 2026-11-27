using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;

namespace Pitta
{
    /// <summary>
    /// Shows an image directly on the Grasshopper canvas in a resizable, zoomable viewer and
    /// passes the image through unchanged.
    /// </summary>
    public class Pitta_InternalViewer : GH_Component
    {
        public const float DefaultWidth = 240f;
        public const float DefaultHeight = 180f;
        public const float MinWidth = 220f;   // room for the Save button, zoom slider and grip
        public const float MinHeight = 80f;
        public const float MaxSize = 4000f;

        private const string WidthKey = "ViewerWidth";
        private const string HeightKey = "ViewerHeight";
        private const string SmoothKey = "SmoothScaling";
        private const string SaveScaleKey = "SaveScale";

        private ViewerImage _display;
        private object _source;          // the displayed input, kept for saving at full quality
        private ViewerImage _pending;
        private object _pendingSource;
        private int _imageCount;

        public Pitta_InternalViewer()
          : base("Internal Viewer", "ViewInt",
              "Shows an image on the canvas. Zoom with the slider, drag the image to pan, double-click to fit and drag the corner grip to resize. The image is passed through unchanged.",
              "Pitta", "Utility")
        {
        }

        public override void CreateAttributes()
        {
            m_attributes = new InternalViewerAttributes(this);
        }

        /// <summary>Size of the image area on the canvas, in canvas units. Saved with the file.</summary>
        public SizeF ViewerSize { get; private set; } = new SizeF(DefaultWidth, DefaultHeight);

        /// <summary>Smooth instead of crisp (nearest-neighbour) scaling. Saved with the file.</summary>
        public bool SmoothScaling { get; private set; }

        internal ViewerImage DisplayImage => _display;

        internal bool HasImage => _display != null && _source != null;

        internal void SetViewerSize(SizeF size)
        {
            ViewerSize = new SizeF(Clamp(size.Width, MinWidth, MaxSize), Clamp(size.Height, MinHeight, MaxSize));
            Attributes?.ExpireLayout();
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Bitmap", "Bmp", "The image to show (Eto or System.Drawing bitmap)", GH_ParamAccess.item);
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The input image, passed through unchanged", GH_ParamAccess.item);
        }

        protected override void BeforeSolveInstance()
        {
            _imageCount = 0;
            _pending = null;
            _pendingSource = null;
            base.BeforeSolveInstance();
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            IGH_Goo goo = null;
            if (!DA.GetData(0, ref goo) || goo == null) return;

            // Pass-through, whatever the input is
            DA.SetData(0, goo);
            _imageCount++;

            // Only the first image is shown
            if (_pending != null) return;

            object value = goo is GH_ObjectWrapper wrapper ? wrapper.Value : goo.ScriptVariable();
            try
            {
                Bitmap sys = ToSystemBitmap(value, out bool owned);
                if (sys == null)
                {
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Input must be an Eto.Drawing.Bitmap or System.Drawing.Bitmap.");
                    return;
                }

                try
                {
                    _pending = new ViewerImage(sys);
                    _pendingSource = value;
                }
                finally
                {
                    if (owned) sys.Dispose();
                }
            }
            catch (Exception ex)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Could not display the image: " + ex.Message);
            }
        }

        protected override void AfterSolveInstance()
        {
            base.AfterSolveInstance();

            ViewerImage old = _display;
            _display = _pending;
            _source = _pendingSource;
            _pending = null;
            _pendingSource = null;
            old?.Dispose();

            if (_imageCount > 1)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, $"{_imageCount} images were supplied; showing the first.");
        }

        private static Bitmap ToSystemBitmap(object value, out bool owned)
        {
            owned = false;
            if (value is Bitmap sys) return sys;
            if (value is Eto.Drawing.Bitmap eto)
            {
                owned = true;
                return ImagePipelineUtils.ConvertToSystemBitmap(eto);
            }
            return null;
        }

        /// <summary>Asks for a file name and saves the displayed image at full resolution.</summary>
        internal void SaveImageInteractive()
        {
            if (!HasImage) return;

            var dialog = new Eto.Forms.SaveFileDialog { Title = "Save Image", FileName = "image.png" };
            dialog.Filters.Add(new Eto.Forms.FileFilter("PNG Image", ".png"));
            dialog.Filters.Add(new Eto.Forms.FileFilter("JPEG Image", ".jpg", ".jpeg"));
            dialog.Filters.Add(new Eto.Forms.FileFilter("Bitmap Image", ".bmp"));
            if (dialog.ShowDialog(Rhino.UI.RhinoEtoApp.MainWindow) != Eto.Forms.DialogResult.Ok) return;

            try
            {
                string saved = SaveImage(dialog.FileName);
                string size = SaveScale > 1 ? $" at {SaveScale}×" : "";
                Rhino.RhinoApp.WriteLine($"Pitta Internal Viewer: image saved{size} to {saved}");
            }
            catch (Exception ex)
            {
                Rhino.UI.Dialogs.ShowMessage("Could not save the image: " + ex.Message, "Internal Viewer");
            }
        }

        /// <summary>Enlargement used when saving: 1, 2, 4 or 8 times, with hard pixel edges. Saved with the file.</summary>
        public int SaveScale { get; private set; } = 1;

        /// <summary>
        /// Saves the displayed image at full resolution, enlarged by <see cref="SaveScale"/>. The format follows
        /// the extension (.png, .jpg/.jpeg, .bmp); without an extension it is saved as .png. Returns the path used.
        /// </summary>
        internal string SaveImage(string path)
        {
            if (!HasImage) throw new InvalidOperationException("There is no image to save.");
            return ImageExport.Save(_source, path, SaveScale);
        }

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendSeparator(menu);

            ToolStripMenuItem smooth = Menu_AppendItem(menu, "Smooth scaling", OnToggleSmooth, true, SmoothScaling);
            smooth.ToolTipText = "Interpolate when scaling. Off: crisp, hard-edged pixels (best for dithered images).";

            Menu_AppendItem(menu, "Fit image to viewer", (s, e) =>
            {
                (Attributes as InternalViewerAttributes)?.ResetView();
                Grasshopper.Instances.RedrawCanvas();
            }, HasImage);

            Menu_AppendItem(menu, "Save image...", (s, e) => SaveImageInteractive(), HasImage);

            ToolStripMenuItem saveSize = Menu_AppendItem(menu, "Save size");
            foreach (int factor in ImageExport.SaveScales)
            {
                int f = factor;
                var item = new ToolStripMenuItem($"{f}×", null, (s, e) =>
                {
                    RecordUndoEvent("Save Size");
                    SaveScale = f;
                })
                { Checked = SaveScale == f, ToolTipText = f == 1 ? "Original pixel size" : $"Every pixel becomes a crisp {f}×{f} square" };
                saveSize.DropDownItems.Add(item);
            }
        }

        private void OnToggleSmooth(object sender, EventArgs e)
        {
            RecordUndoEvent("Smooth Scaling");
            SmoothScaling = !SmoothScaling;
            Grasshopper.Instances.RedrawCanvas();
        }

        public override void RemovedFromDocument(GH_Document document)
        {
            _display?.Dispose();
            _display = null;
            _source = null;
            base.RemovedFromDocument(document);
        }

        public override bool Write(GH_IWriter writer)
        {
            writer.SetDouble(WidthKey, ViewerSize.Width);
            writer.SetDouble(HeightKey, ViewerSize.Height);
            writer.SetBoolean(SmoothKey, SmoothScaling);
            writer.SetInt32(SaveScaleKey, SaveScale);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            float width = reader.ItemExists(WidthKey) ? (float)reader.GetDouble(WidthKey) : DefaultWidth;
            float height = reader.ItemExists(HeightKey) ? (float)reader.GetDouble(HeightKey) : DefaultHeight;
            SetViewerSize(new SizeF(width, height));
            SmoothScaling = reader.ItemExists(SmoothKey) && reader.GetBoolean(SmoothKey);
            SaveScale = reader.ItemExists(SaveScaleKey) ? Math.Max(1, reader.GetInt32(SaveScaleKey)) : 1;
            return base.Read(reader);
        }

        private static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("InternalViewer");

        public override Guid ComponentGuid => new Guid("C4E1B7A9-3D52-4F86-9A0B-7E2D5F318C64");
    }
}
