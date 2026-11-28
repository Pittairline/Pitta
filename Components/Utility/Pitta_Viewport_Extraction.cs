using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

using GH_IO.Serialization;
using Grasshopper.Kernel;
using Rhino.Display;

namespace Pitta
{
    /// <summary>
    /// Captures a Rhino viewport at full resolution, as displayed or in a lo-fi look or another display
    /// mode, without changing the viewport. Also outputs a depth and a line pass, and the palette,
    /// algorithm and mapping that suit the look. Live recaptures while the view changes.
    /// </summary>
    public class Pitta_Viewport_Extraction : ImageOutputComponent
    {
        private const string StyleKey = "CaptureStyle";
        private const string DocumentLightsKey = "DocumentLights";

        private CaptureStyle _style = CaptureStyle.Displayed;
        private bool _documentLights;
        private bool _previewInViewport;
        private bool _live;

        private readonly LiveCaptureMonitor _monitor;
        private readonly ViewportPreviewMode _preview = new ViewportPreviewMode();

        // Last capture, re-used while neither Run nor Live asks for a new one
        private Bitmap _image, _depth, _lines;

        public Pitta_Viewport_Extraction()
          : base("Extract Viewport Image", "ExtractView",
              "Captures a Rhino viewport at full resolution: as displayed, in a lo-fi look (1-Bit, Photocopy, Blueprint, Phosphor, CGA, Heat, Riso) or in any display mode, without changing the viewport. Also outputs depth and line passes and the palette and algorithm that suit the look. Live recaptures while the view changes; Trigger captures every frame of a slider animation.",
              "Pitta", "Utility")
        {
            _monitor = new LiveCaptureMonitor(this);
        }

        public override void CreateAttributes()
        {
            m_attributes = new ViewportExtractionAttributes(this);
        }

        public CaptureStyle Style => _style;
        public bool DocumentLights => _documentLights;
        public bool PreviewInViewport => _previewInViewport;
        public bool Live => _live;

        /// <summary>Selects a capture style and recomputes. Undoable.</summary>
        public void SetStyle(CaptureStyle style)
        {
            if (style == null || style.Key == _style.Key) return;
            RecordUndoEvent("Capture Look");
            _style = style;
            ExpireSolution(true);
        }

        /// <summary>Steps through <see cref="CaptureStyle.All"/>, wrapping around.</summary>
        public void StepStyle(int delta)
        {
            List<CaptureStyle> all = CaptureStyle.All();
            int index = all.FindIndex(s => s.Key == _style.Key);
            int next = (((index < 0 ? 0 : index) + delta) % all.Count + all.Count) % all.Count;
            SetStyle(all[next]);
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Captures once when true. Use a button", GH_ParamAccess.item, false); // 0
            pManager.AddTextParameter("Viewport Name", "VN", "The exact name of the viewport. If omitted, the active viewport is used", GH_ParamAccess.item); // 1
            pManager.AddBooleanParameter("Live", "Live", "Recapture automatically while the view or the Rhino objects change", GH_ParamAccess.item, false); // 2
            pManager.AddColourParameter("Background", "BG", "Optional: background colour, overriding the look", GH_ParamAccess.item); // 3
            pManager.AddColourParameter("Objects", "Obj", "Optional: object colour, overriding the look", GH_ParamAccess.item); // 4
            pManager.AddColourParameter("Edges", "Edg", "Optional: edge and curve colour, overriding the look", GH_ParamAccess.item); // 5
            pManager.AddIntegerParameter("Edge Width", "EW", "Optional: edge and curve thickness in pixels, overriding the look", GH_ParamAccess.item); // 6
            pManager.AddBooleanParameter("Shadows", "Sh", "Optional: shadows on or off, overriding the look", GH_ParamAccess.item); // 7
            pManager.AddGenericParameter("Trigger", "Trg",
                "Optional: connect anything that changes per frame, e.g. the animation slider or the animated geometry. " +
                "While connected, every recompute captures (also with Run off), and Grasshopper finishes that geometry before the capture, " +
                "so each animation frame shows the current state", GH_ParamAccess.tree); // 8

            for (int i = 1; i < 9; i++)
                pManager[i].Optional = true;
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The captured viewport at full resolution." + ImageOutputNote, GH_ParamAccess.item); // 0
            pManager.AddGenericParameter("Depth", "Dpt", "Depth pass: near is light, far is dark, background black. Captured while connected", GH_ParamAccess.item); // 1
            pManager.AddGenericParameter("Lines", "Lns", "Line pass: edges and outlines in black on white. Captured while connected", GH_ParamAccess.item); // 2
            pManager.AddColourParameter("Palette", "Plt", "The palette that suits the look (empty for display modes)", GH_ParamAccess.list); // 3
            pManager.AddIntegerParameter("Algorithm", "Alg", "The dithering algorithm that suits the look, as Multi Dither's Algorithm number", GH_ParamAccess.item); // 4
            pManager.AddIntegerParameter("Mapping", "Map", "The palette mapping that suits the look, as Multi Dither's Mapping number (0 = Nearest, 1 = Ramp)", GH_ParamAccess.item); // 5
            pManager.AddTextParameter("Look", "Look", "Name of the look or display mode used", GH_ParamAccess.item); // 6
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            bool run = false, live = false;
            string viewportName = null;
            DA.GetData(0, ref run);
            DA.GetData(1, ref viewportName);
            DA.GetData(2, ref live);
            _live = live;

            // A connected Trigger captures on every recompute (its data is only used to order the solution)
            bool triggered = Params.Input[8].SourceCount > 0 || !Params.Input[8].VolatileData.IsEmpty;

            var overrides = new CaptureOverrides { DocumentLights = _documentLights };
            Color colour = Color.Empty;
            if (DA.GetData(3, ref colour)) overrides.Background = colour;
            if (DA.GetData(4, ref colour)) overrides.Objects = colour;
            if (DA.GetData(5, ref colour)) overrides.Edges = colour;
            int edgeWidth = 0;
            if (DA.GetData(6, ref edgeWidth)) overrides.EdgeWidth = Math.Max(1, edgeWidth);
            bool shadows = false;
            if (DA.GetData(7, ref shadows)) overrides.Shadows = shadows;

            // What suits the look (also without a capture)
            LofiLook look = _style.Look;
            if (look != null)
            {
                int paletteIndex = PalettePresets.IndexOf(look.Palette);
                if (paletteIndex >= 0) DA.SetDataList(3, PalettePresets.All[paletteIndex].Colours);
                int algorithmIndex = DitherAlgorithms.IndexOf(look.Algorithm);
                if (algorithmIndex >= 0) DA.SetData(4, algorithmIndex);
                DA.SetData(5, (int)look.Mapping);
            }
            DA.SetData(6, _style.Name);

            Rhino.RhinoDoc doc = Rhino.RhinoDoc.ActiveDoc;
            RhinoView view = null;
            if (doc != null)
                view = string.IsNullOrEmpty(viewportName) ? doc.Views.ActiveView : doc.Views.Find(viewportName, false);
            if (view == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, doc == null ? "No active Rhino document." : "Viewport not found.");
                _monitor.Stop();
                return;
            }

            // Live: watch this viewport; preview: show the look in the viewport itself
            if (live) _monitor.Watch(view.ActiveViewport);
            else _monitor.Stop();

            if (_previewInViewport)
                _preview.Show(view, ViewportCapture.BaseModeId(_style, view.ActiveViewport), a => ViewportCapture.Configure(a, _style, overrides));
            else if (_preview.IsShown)
                _preview.Hide();

            if (run || live || triggered)
            {
                DisplayPipelineAttributes attributes = ViewportCapture.BuildAttributes(_style, overrides, view.ActiveViewport);
                Bitmap image = ViewportCapture.CaptureImage(view, attributes, OnPingDocument(), hideAxes: !_style.IsDisplayed);
                if (image == null)
                {
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Failed to capture the viewport.");
                    return;
                }
                _image = image;
                _depth = Params.Output[1].Recipients.Count > 0 ? ViewportCapture.CaptureDepth(view) : null;
                _lines = Params.Output[2].Recipients.Count > 0
                    ? ViewportCapture.CaptureLines(view, overrides.EdgeWidth ?? (attributes?.SurfaceEdgeThickness ?? 2), OnPingDocument())
                    : null;
            }
            else if (_image == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Press Run, switch Live on or connect a Trigger to capture.");
            }

            if (_image != null) SetImageOutput(DA, 0, _image);
            if (_depth != null) SetImageOutput(DA, 1, _depth);
            if (_lines != null) SetImageOutput(DA, 2, _lines);
        }

        // ---------------------------------------------------------------- menu

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendSeparator(menu);

            ToolStripMenuItem looks = Menu_AppendItem(menu, "Look");
            ViewportExtractionAttributes.FillStyleMenu(this, looks.DropDown);

            ToolStripMenuItem lights = Menu_AppendItem(menu, "Use document lights", (s, e) =>
            {
                RecordUndoEvent("Document Lights");
                _documentLights = !_documentLights;
                ExpireSolution(true);
            }, true, _documentLights);
            lights.ToolTipText = "Light the capture with the lights placed in the Rhino document instead of the look's own lighting (Rhino 9 and recent Rhino 8).";

            ToolStripMenuItem preview = Menu_AppendItem(menu, "Preview look in viewport", (s, e) => SetPreview(!_previewInViewport), true, _previewInViewport);
            preview.ToolTipText = "Shows the look in the Rhino viewport itself while switched on. Display modes are not changed; the viewport goes back to normal when you switch it off.";
        }

        public void SetPreview(bool on)
        {
            _previewInViewport = on;
            if (!on) _preview.Hide();
            ExpireSolution(true);
        }

        // ---------------------------------------------------------------- lifetime

        public override void RemovedFromDocument(GH_Document document)
        {
            _monitor.Dispose();
            _preview.Hide();
            _previewInViewport = false;
            base.RemovedFromDocument(document);
        }

        public override void DocumentContextChanged(GH_Document document, GH_DocumentContext context)
        {
            if (context == GH_DocumentContext.Close || context == GH_DocumentContext.Unloaded)
            {
                _monitor.Stop();
                _preview.Hide();
                _previewInViewport = false;
            }
            base.DocumentContextChanged(document, context);
        }

        public override void AddedToDocument(GH_Document document)
        {
            base.AddedToDocument(document);
        }

        public override bool Write(GH_IWriter writer)
        {
            writer.SetString(StyleKey, _style.Key);
            writer.SetBoolean(DocumentLightsKey, _documentLights);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            if (reader.ItemExists(StyleKey)) _style = CaptureStyle.FromKey(reader.GetString(StyleKey));
            if (reader.ItemExists(DocumentLightsKey)) _documentLights = reader.GetBoolean(DocumentLightsKey);
            return base.Read(reader);
        }

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("ExtractViewport");

        public override Guid ComponentGuid => new Guid("9C075D23-9508-4BB2-83BD-88A69747468E");
    }
}
