using System;
using System.Collections.Generic;
using System.Drawing;

using Grasshopper.Kernel;
using Rhino.Display;

namespace Pitta
{
    /// <summary>
    /// What a capture looks like: the viewport as displayed, a lo-fi look, or any Rhino display mode.
    /// Stored in files as a key: "displayed", "look:&lt;name&gt;" or "mode:&lt;guid&gt;".
    /// </summary>
    public sealed class CaptureStyle
    {
        public const string DisplayedKey = "displayed";

        private CaptureStyle(string key, string name, LofiLook look, Guid modeId)
        {
            Key = key;
            Name = name;
            Look = look;
            ModeId = modeId;
        }

        public string Key { get; }
        public string Name { get; }

        /// <summary>The lo-fi look, or null.</summary>
        public LofiLook Look { get; }

        /// <summary>The Rhino display mode, or Guid.Empty.</summary>
        public Guid ModeId { get; }

        public bool IsDisplayed => Key == DisplayedKey;

        public string Kind => IsDisplayed ? "Viewport as displayed" : Look != null ? "Lo-fi look" : "Rhino display mode";

        public static CaptureStyle Displayed { get; } = new CaptureStyle(DisplayedKey, "As Displayed", null, Guid.Empty);

        public static CaptureStyle FromLook(LofiLook look) => new CaptureStyle("look:" + look.Name, look.Name, look, Guid.Empty);

        public static CaptureStyle FromMode(DisplayModeDescription mode) => new CaptureStyle("mode:" + mode.Id, mode.EnglishName, null, mode.Id);

        /// <summary>All styles in menu order: As Displayed, the looks, then Rhino's display modes.</summary>
        public static List<CaptureStyle> All()
        {
            var list = new List<CaptureStyle> { Displayed };
            foreach (LofiLook look in LofiLooks.All)
                list.Add(FromLook(look));
            foreach (DisplayModeDescription mode in DisplayModeDescription.GetDisplayModes())
                if (mode.EnglishName != ViewportPreviewMode.LegacyModeName)
                    list.Add(FromMode(mode));
            return list;
        }

        /// <summary>Resolves a stored key; unknown keys (e.g. a deleted display mode) fall back to As Displayed.</summary>
        public static CaptureStyle FromKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key == DisplayedKey) return Displayed;
            if (key.StartsWith("look:", StringComparison.Ordinal))
            {
                int i = LofiLooks.IndexOf(key.Substring(5));
                return i >= 0 ? FromLook(LofiLooks.All[i]) : Displayed;
            }
            if (key.StartsWith("mode:", StringComparison.Ordinal) && Guid.TryParse(key.Substring(5), out Guid id))
            {
                DisplayModeDescription mode = DisplayModeDescription.GetDisplayMode(id);
                return mode != null ? FromMode(mode) : Displayed;
            }
            return Displayed;
        }
    }

    /// <summary>Optional changes from the component's inputs, applied on top of the style.</summary>
    public sealed class CaptureOverrides
    {
        public Color? Background;
        public Color? Objects;
        public Color? Edges;
        public int? EdgeWidth;
        public bool? Shadows;
        public bool DocumentLights;

        public bool Any => Background.HasValue || Objects.HasValue || Edges.HasValue || EdgeWidth.HasValue || Shadows.HasValue || DocumentLights;
    }

    /// <summary>Viewport captures: main image, depth pass and line pass.</summary>
    internal static class ViewportCapture
    {
        /// <summary>Base display mode of a style for the given viewport.</summary>
        public static Guid BaseModeId(CaptureStyle style, RhinoViewport viewport)
        {
            if (style.Look != null) return style.Look.BaseModeId;
            if (style.ModeId != Guid.Empty) return style.ModeId;
            return viewport.DisplayMode.Id;
        }

        /// <summary>Applies a style and overrides to display settings (a copy, or the temporary preview mode).</summary>
        public static void Configure(DisplayPipelineAttributes a, CaptureStyle style, CaptureOverrides o)
        {
            if (!style.IsDisplayed) DisplayTweaks.CleanView(a);
            style.Look?.Apply(a);

            if (o == null) return;
            if (o.Background.HasValue) a.SetFill(o.Background.Value);
            if (o.Objects.HasValue) DisplayTweaks.ObjectColour(a, o.Objects.Value);
            if (o.Edges.HasValue || o.EdgeWidth.HasValue)
                DisplayTweaks.Edges(a, o.Edges, o.EdgeWidth ?? Math.Max(1, a.SurfaceEdgeThickness));
            if (o.Shadows.HasValue) DisplayTweaks.Shadows(a, o.Shadows.Value, a.ShadowColor);
            if (o.DocumentLights) DisplayTweaks.Lighting(a, "SceneLighting");
        }

        /// <summary>
        /// Display settings for a capture: a copy of the base mode's settings with the style and overrides
        /// applied. The copy is never saved, so Rhino's display modes stay unchanged.
        /// Returns null for an unchanged "As Displayed" capture.
        /// </summary>
        public static DisplayPipelineAttributes BuildAttributes(CaptureStyle style, CaptureOverrides o, RhinoViewport viewport)
        {
            if (style.IsDisplayed && (o == null || !o.Any)) return null;

            DisplayModeDescription mode = DisplayModeDescription.GetDisplayMode(BaseModeId(style, viewport));
            if (mode == null) return null;
            DisplayPipelineAttributes a = mode.DisplayAttributes;
            Configure(a, style, o);
            return a;
        }

        /// <summary>
        /// Full-resolution capture. Grasshopper's preview geometry takes the look's object colour if it has
        /// one; <paramref name="hideAxes"/> also hides the viewport's world axes icon.
        /// </summary>
        public static Bitmap CaptureImage(RhinoView view, DisplayPipelineAttributes attributes, GH_Document ghDocument, bool hideAxes)
        {
            Size size = view.ActiveViewport.Size;
            if (attributes == null) return view.CaptureToBitmap(size);

            Color? previewColour = DisplayTweaks.CustomObjectColour(attributes);
            if (ghDocument == null || !previewColour.HasValue)
                return Capture(view, size, attributes, hideAxes);

            Color normal = ghDocument.PreviewColour, selected = ghDocument.PreviewColourSelected;
            try
            {
                ghDocument.PreviewColour = previewColour.Value;
                ghDocument.PreviewColourSelected = previewColour.Value;
                return Capture(view, size, attributes, hideAxes);
            }
            finally
            {
                ghDocument.PreviewColour = normal;
                ghDocument.PreviewColourSelected = selected;
            }
        }

        /// <summary>
        /// The world axes icon follows the viewport's own flag as well as the display settings, so the
        /// flag is switched off for the capture and restored straight after.
        /// </summary>
        private static Bitmap Capture(RhinoView view, Size size, DisplayPipelineAttributes attributes, bool hideAxes)
        {
            RhinoViewport viewport = view.ActiveViewport;
            if (!hideAxes || !viewport.WorldAxesVisible)
                return view.CaptureToBitmap(size, attributes);
            try
            {
                viewport.WorldAxesVisible = false;
                return view.CaptureToBitmap(size, attributes);
            }
            finally
            {
                viewport.WorldAxesVisible = true;
            }
        }

        /// <summary>Depth pass: near is light, far is dark, background black.</summary>
        public static Bitmap CaptureDepth(RhinoView view)
        {
            using (var z = new ZBufferCapture(view.ActiveViewport))
            {
                z.ShowCurves(false);
                z.ShowIsocurves(false);
                z.ShowAnnotations(false);
                z.ShowPoints(false);
                z.ShowText(false);
                z.ShowLights(false);
                z.ShowMeshWires(false);
                Bitmap dib = z.GrayscaleDib();
                if (dib == null) return null;
                var depth = new Bitmap(dib);
                dib.Dispose();
                depth.RotateFlip(RotateFlipType.RotateNoneFlipY);   // the depth buffer is stored bottom-up
                return depth;
            }
        }

        /// <summary>
        /// Line pass: visible edges and outlines as black lines on white, hidden lines removed.
        /// </summary>
        /// <remarks>
        /// Only a viewport that is really in Technical mode removes hidden lines and draws silhouettes;
        /// a capture with (a copy of) Technical's settings draws every edge, X-ray style. So the viewport
        /// is switched to Technical for the capture and back straight after (no display mode is created
        /// or changed), and the line settings are applied to that one frame through a display hook.
        /// Technical mode still shades the white surfaces, so the result is thresholded: dark lines
        /// stay black, everything else turns white.
        /// </remarks>
        public static Bitmap CaptureLines(RhinoView view, int edgeWidth, GH_Document ghDocument)
        {
            DisplayModeDescription technical = DisplayModeDescription.GetDisplayMode(DisplayModeDescription.TechId);
            if (technical == null) return null;

            RhinoViewport viewport = view.ActiveViewport;
            Guid viewportId = viewport.Id;
            int width = Math.Max(1, edgeWidth);
            void Configure(object sender, CalculateBoundingBoxEventArgs e)
            {
                if (e.Viewport == null || e.Viewport.Id != viewportId) return;
                DisplayPipelineAttributes a = e.Display.DisplayPipelineAttributes;
                if (a == null) return;
                DisplayTweaks.CleanView(a);
                a.SetFill(Color.White);
                DisplayTweaks.ObjectColour(a, Color.White);
                DisplayTweaks.Finish(a, shine: 0, unlit: true);
                DisplayTweaks.Lighting(a, "None");
                DisplayTweaks.Shadows(a, false, Color.White);
                DisplayTweaks.Edges(a, Color.Black, width);
            }

            DisplayModeDescription originalMode = viewport.DisplayMode;
            bool axes = viewport.WorldAxesVisible;
            Color previewNormal = Color.Empty, previewSelected = Color.Empty;
            if (ghDocument != null)
            {
                previewNormal = ghDocument.PreviewColour;
                previewSelected = ghDocument.PreviewColourSelected;
            }

            DisplayPipeline.CalculateBoundingBox += Configure;
            try
            {
                viewport.DisplayMode = technical;
                viewport.WorldAxesVisible = false;
                if (ghDocument != null)
                {
                    ghDocument.PreviewColour = Color.White;
                    ghDocument.PreviewColourSelected = Color.White;
                }
                using (Bitmap raw = view.CaptureToBitmap(viewport.Size))
                    return raw == null ? null : ToLines(raw);
            }
            finally
            {
                DisplayPipeline.CalculateBoundingBox -= Configure;
                if (viewport.DisplayMode.Id != originalMode.Id) viewport.DisplayMode = originalMode;
                viewport.WorldAxesVisible = axes;
                if (ghDocument != null)
                {
                    ghDocument.PreviewColour = previewNormal;
                    ghDocument.PreviewColourSelected = previewSelected;
                }
            }
        }

        /// <summary>Dark pixels (the lines) become black, light ones white, with a short soft ramp for anti-aliasing.</summary>
        private static Bitmap ToLines(Bitmap raw)
        {
            const int black = 32, white = 80;
            int w = raw.Width, h = raw.Height;
            var lines = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, w, h);
            System.Drawing.Imaging.BitmapData src = raw.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            System.Drawing.Imaging.BitmapData dst = lines.LockBits(rect, System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(src.Scan0, y * src.Stride), row, 0, row.Length);
                    for (int i = 0; i < row.Length; i += 4)
                    {
                        int l = Algorithms.PaletteLookup.Luminance(row[i + 2], row[i + 1], row[i]);
                        byte v = l <= black ? (byte)0 : l >= white ? (byte)255 : (byte)((l - black) * 255 / (white - black));
                        row[i] = row[i + 1] = row[i + 2] = v;
                        row[i + 3] = 255;
                    }
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, IntPtr.Add(dst.Scan0, y * dst.Stride), row.Length);
                }
            }
            finally
            {
                raw.UnlockBits(src);
                lines.UnlockBits(dst);
            }
            return lines;
        }
    }
}
