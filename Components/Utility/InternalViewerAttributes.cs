using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;

namespace Pitta
{
    /// <summary>
    /// Canvas UI of the Internal Viewer: an image area under the component (drag to pan, double-click
    /// to fit) and a bar with a Save button, a zoom slider and a corner grip to resize.
    /// Only Grasshopper's own mouse events for components are used; nothing outside the component is hooked.
    /// </summary>
    public class InternalViewerAttributes : GH_ComponentAttributes
    {
        private const float Margin = 3f;
        private const float BarHeight = 18f;
        private const float SaveButtonWidth = 92f;
        private const float ZoomLabelWidth = 30f;
        private const float KnobRadius = 5f;
        private const float MaxPixelSize = 64f;    // max canvas units per image pixel
        private const int CheckerSquare = 8;

        private static Bitmap _checkerTile;

        private RectangleF _imageArea;
        private RectangleF _saveButton;
        private RectangleF _slider;
        private RectangleF _zoomLabel;
        private RectangleF _grip;

        // View state: zoom 1 = image fitted into the area; pan is an offset from the centred position
        private float _zoom = 1f;
        private PointF _pan = PointF.Empty;
        private Size _lastImageSize = Size.Empty;

        private enum DragMode { None, Pan, Resize, Slider }
        private DragMode _drag = DragMode.None;
        private PointF _dragStart;
        private SizeF _dragStartSize;
        private PointF _dragStartPan;

        public InternalViewerAttributes(Pitta_InternalViewer owner) : base(owner)
        {
        }

        private Pitta_InternalViewer Viewer => (Pitta_InternalViewer)Owner;

        /// <summary>Current zoom relative to the fitted view (1 = fitted).</summary>
        internal float Zoom => _zoom;

        protected override void Layout()
        {
            Pivot = GH_Convert.ToPoint(Pivot);
            SizeF view = Viewer.ViewerSize;

            // Standard component layout, widened to the viewer width
            float minWidth = view.Width + (2f * Margin);
            RectangleF box = LayoutComponentBox(Owner);
            LayoutInputParams(Owner, box);
            LayoutOutputParams(Owner, box);
            RectangleF bounds = LayoutBounds(Owner, box);
            if (bounds.Width < minWidth)
            {
                box.Width += minWidth - bounds.Width;
                LayoutInputParams(Owner, box);
                LayoutOutputParams(Owner, box);
                bounds = LayoutBounds(Owner, box);
            }
            m_innerBounds = box;

            float areaWidth = bounds.Width - (2f * Margin);
            _imageArea = new RectangleF(bounds.X + Margin, bounds.Bottom + 2f, areaWidth, view.Height);

            // Bottom bar: [Save image...] [---o--- slider] [2.4x] [grip]
            float barY = _imageArea.Bottom + 3f;
            _saveButton = new RectangleF(_imageArea.X, barY, SaveButtonWidth, BarHeight);
            _grip = new RectangleF(_imageArea.Right - BarHeight, barY, BarHeight, BarHeight);
            _zoomLabel = new RectangleF(_grip.Left - 4f - ZoomLabelWidth, barY, ZoomLabelWidth, BarHeight);
            _slider = RectangleF.FromLTRB(_saveButton.Right + 8f, barY, _zoomLabel.Left - 2f, barY + BarHeight);

            bounds.Height += 2f + view.Height + 3f + BarHeight + Margin;
            Bounds = bounds;
        }

        // ---------------------------------------------------------------- view maths

        internal void ResetView()
        {
            _zoom = 1f;
            _pan = PointF.Empty;
        }

        private float FitScale(ViewerImage img) => Math.Min(_imageArea.Width / img.Width, _imageArea.Height / img.Height);

        private float MaxZoom(ViewerImage img) => Math.Max(1f, MaxPixelSize / FitScale(img));

        private RectangleF ImageRect(ViewerImage img)
        {
            float scale = FitScale(img) * _zoom;
            float w = img.Width * scale;
            float h = img.Height * scale;
            float x = _imageArea.X + ((_imageArea.Width - w) / 2f) + _pan.X;
            float y = _imageArea.Y + ((_imageArea.Height - h) / 2f) + _pan.Y;
            return new RectangleF(x, y, w, h);
        }

        /// <summary>Keeps the image covering the area when zoomed in, and centred when it is smaller.</summary>
        private void ClampPan(ViewerImage img)
        {
            float scale = FitScale(img) * _zoom;
            float maxX = Math.Max(0f, ((img.Width * scale) - _imageArea.Width) / 2f);
            float maxY = Math.Max(0f, ((img.Height * scale) - _imageArea.Height) / 2f);
            _pan = new PointF(Math.Max(-maxX, Math.Min(maxX, _pan.X)), Math.Max(-maxY, Math.Min(maxY, _pan.Y)));
        }

        /// <summary>A new image with different dimensions starts fitted; same-size updates keep the view.</summary>
        private void SyncImage(ViewerImage img)
        {
            var size = new Size(img.Width, img.Height);
            if (size != _lastImageSize)
            {
                ResetView();
                _lastImageSize = size;
            }
        }

        /// <summary>Sets the zoom, keeping the image point under <paramref name="anchor"/> in place.</summary>
        internal void SetZoom(float zoom, PointF anchor)
        {
            ViewerImage img = Viewer.DisplayImage;
            if (img == null) return;

            SyncImage(img);
            ClampPan(img);
            RectangleF before = ImageRect(img);

            float fit = FitScale(img);
            float u = (anchor.X - before.X) / before.Width;
            float v = (anchor.Y - before.Y) / before.Height;

            _zoom = Math.Max(1f, Math.Min(MaxZoom(img), zoom));
            float w = img.Width * fit * _zoom;
            float h = img.Height * fit * _zoom;
            float centredX = _imageArea.X + ((_imageArea.Width - w) / 2f);
            float centredY = _imageArea.Y + ((_imageArea.Height - h) / 2f);
            _pan = new PointF(anchor.X - (u * w) - centredX, anchor.Y - (v * h) - centredY);
            ClampPan(img);
        }

        // The slider maps logarithmically between fitted (1x) and the maximum zoom, so it feels even.
        private float SliderLeft => _slider.Left + KnobRadius;
        private float SliderRight => _slider.Right - KnobRadius;

        private float ZoomToSlider(float zoom, float maxZoom) =>
            maxZoom <= 1.0001f ? 0f : (float)(Math.Log(zoom) / Math.Log(maxZoom));

        private void SetZoomFromSlider(float canvasX)
        {
            ViewerImage img = Viewer.DisplayImage;
            if (img == null) return;

            float t = (canvasX - SliderLeft) / Math.Max(1f, SliderRight - SliderLeft);
            t = Math.Max(0f, Math.Min(1f, t));
            float zoom = (float)Math.Exp(t * Math.Log(MaxZoom(img)));

            // Zoom around the centre of what is currently visible
            SetZoom(zoom, new PointF(_imageArea.X + (_imageArea.Width / 2f), _imageArea.Y + (_imageArea.Height / 2f)));
        }

        private bool SliderEnabled
        {
            get
            {
                ViewerImage img = Viewer.DisplayImage;
                return img != null && MaxZoom(img) > 1.0001f;
            }
        }

        // ---------------------------------------------------------------- drawing

        protected override void Render(GH_Canvas canvas, Graphics graphics, GH_CanvasChannel channel)
        {
            base.Render(canvas, graphics, channel);
            if (channel != GH_CanvasChannel.Objects) return;

            using (var background = new SolidBrush(Color.FromArgb(70, 70, 70)))
            {
                graphics.FillRectangle(background, _imageArea);
            }

            ViewerImage img = Viewer.DisplayImage;
            if (img == null)
            {
                if (canvas.Viewport.Zoom >= 0.5f)
                {
                    using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var text = new SolidBrush(Color.FromArgb(190, 190, 190)))
                    {
                        graphics.DrawString("No image", GH_FontServer.Standard, text, _imageArea, format);
                    }
                }
            }
            else
            {
                DrawImage(canvas, graphics, img);
            }

            using (var edge = new Pen(Color.FromArgb(40, 40, 40)))
            {
                graphics.DrawRectangle(edge, _imageArea.X, _imageArea.Y, _imageArea.Width, _imageArea.Height);
            }

            GH_Palette palette = Viewer.HasImage ? GH_Palette.Black : GH_Palette.Grey;
            Rectangle button = Rectangle.Round(_saveButton);
            using (GH_Capsule capsule = GH_Capsule.CreateTextCapsule(button, button, palette, "Save image...", 2, 0))
            {
                capsule.Render(graphics, Selected, Owner.Locked, false);
            }

            DrawSlider(canvas, graphics, img);
            DrawGrip(graphics, _grip);
        }

        private void DrawImage(GH_Canvas canvas, Graphics graphics, ViewerImage img)
        {
            SyncImage(img);
            ClampPan(img);

            RectangleF r = ImageRect(img);
            RectangleF visible = RectangleF.Intersect(r, _imageArea);
            if (visible.Width <= 0f || visible.Height <= 0f) return;

            GraphicsState state = graphics.Save();
            try
            {
                graphics.SetClip(_imageArea, CombineMode.Intersect);

                // Checkerboard behind the image so transparent areas are visible
                using (var checker = new TextureBrush(CheckerTile, WrapMode.Tile))
                {
                    checker.TranslateTransform(r.X, r.Y);
                    graphics.FillRectangle(checker, visible);
                }

                // Pick a resolution matching the on-screen size, and crisp or smooth sampling
                double devicePixelsPerImagePixel = (r.Width / img.Width) * canvas.Viewport.Zoom;
                Bitmap level = img.SelectLevel(devicePixelsPerImagePixel);
                bool crisp = !Viewer.SmoothScaling && devicePixelsPerImagePixel >= 1.0;
                graphics.InterpolationMode = crisp ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;

                // Only the visible part of the image is drawn
                var source = new RectangleF(
                    (visible.X - r.X) / r.Width * level.Width,
                    (visible.Y - r.Y) / r.Height * level.Height,
                    visible.Width / r.Width * level.Width,
                    visible.Height / r.Height * level.Height);
                PointF[] destination =
                {
                    new PointF(visible.Left, visible.Top),
                    new PointF(visible.Right, visible.Top),
                    new PointF(visible.Left, visible.Bottom),
                };

                using (var attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    graphics.DrawImage(level, destination, source, GraphicsUnit.Pixel, attributes);
                }
            }
            finally
            {
                graphics.Restore(state);
            }
        }

        private void DrawSlider(GH_Canvas canvas, Graphics graphics, ViewerImage img)
        {
            bool enabled = SliderEnabled;
            float t = enabled ? ZoomToSlider(_zoom, MaxZoom(img)) : 0f;
            float cy = _slider.Y + (_slider.Height / 2f);
            float left = SliderLeft;
            float right = SliderRight;
            float knobX = left + (t * (right - left));

            SmoothingMode smoothing = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;

            // Track, with the part left of the knob darker
            using (GraphicsPath track = CanvasDrawing.RoundedRectangle(RectangleF.FromLTRB(left, cy - 2f, right, cy + 2f), 2f))
            using (var trackFill = new SolidBrush(Color.FromArgb(enabled ? 150 : 185, enabled ? 150 : 185, enabled ? 150 : 185)))
            {
                graphics.FillPath(trackFill, track);
            }
            if (enabled && knobX > left)
            {
                using (var done = new SolidBrush(Color.FromArgb(60, 60, 60)))
                {
                    graphics.FillRectangle(done, left, cy - 2f, knobX - left, 4f);
                }
            }

            // Knob
            var knob = new RectangleF(knobX - KnobRadius, cy - KnobRadius, KnobRadius * 2f, KnobRadius * 2f);
            using (var knobFill = new SolidBrush(enabled ? Color.White : Color.FromArgb(225, 225, 225)))
            using (var knobEdge = new Pen(enabled ? Color.FromArgb(50, 50, 50) : Color.FromArgb(160, 160, 160), 1.2f))
            {
                graphics.FillEllipse(knobFill, knob);
                graphics.DrawEllipse(knobEdge, knob);
            }
            graphics.SmoothingMode = smoothing;

            // Zoom factor relative to the fitted view
            if (canvas.Viewport.Zoom >= 0.5f)
            {
                float zoom = enabled ? _zoom : 1f;
                string label = (zoom < 9.95f ? zoom.ToString("0.0", CultureInfo.InvariantCulture) : zoom.ToString("0", CultureInfo.InvariantCulture)) + "×";
                using (var format = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                using (var text = new SolidBrush(enabled ? Color.FromArgb(40, 40, 40) : Color.FromArgb(150, 150, 150)))
                {
                    graphics.DrawString(label, GH_FontServer.Small, text, _zoomLabel, format);
                }
            }
        }

        private static Bitmap CheckerTile
        {
            get
            {
                if (_checkerTile == null)
                {
                    var tile = new Bitmap(CheckerSquare * 2, CheckerSquare * 2);
                    using (Graphics g = Graphics.FromImage(tile))
                    using (var dark = new SolidBrush(Color.FromArgb(204, 204, 204)))
                    {
                        g.Clear(Color.White);
                        g.FillRectangle(dark, 0, 0, CheckerSquare, CheckerSquare);
                        g.FillRectangle(dark, CheckerSquare, CheckerSquare, CheckerSquare, CheckerSquare);
                    }
                    _checkerTile = tile;
                }
                return _checkerTile;
            }
        }

        private static void DrawGrip(Graphics g, RectangleF r)
        {
            using (var pen = new Pen(Color.FromArgb(60, 60, 60), 1.2f))
            {
                for (int i = 1; i <= 3; i++)
                {
                    float offset = i * r.Width / 4f;
                    g.DrawLine(pen, r.Right - offset, r.Bottom - 1f, r.Right - 1f, r.Bottom - offset);
                }
            }
        }

        // ---------------------------------------------------------------- mouse

        public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button == MouseButtons.Left)
            {
                PointF p = e.CanvasLocation;

                if (_grip.Contains(p))
                {
                    Owner.RecordUndoEvent("Resize Viewer");
                    _drag = DragMode.Resize;
                    _dragStart = p;
                    _dragStartSize = _imageArea.Size;
                    return GH_ObjectResponse.Capture;
                }

                if (_saveButton.Contains(p))
                {
                    // Open the dialog after the click has been handled, not inside the mouse event
                    if (Viewer.HasImage)
                        Rhino.RhinoApp.InvokeOnUiThread((Action)Viewer.SaveImageInteractive);
                    return GH_ObjectResponse.Handled;
                }

                if (_slider.Contains(p) && SliderEnabled)
                {
                    _drag = DragMode.Slider;
                    SetZoomFromSlider(p.X);
                    sender.Refresh();
                    return GH_ObjectResponse.Capture;
                }

                if (_imageArea.Contains(p) && Viewer.DisplayImage != null)
                {
                    _drag = DragMode.Pan;
                    _dragStart = p;
                    _dragStartPan = _pan;
                    return GH_ObjectResponse.Capture;
                }
            }
            return base.RespondToMouseDown(sender, e);
        }

        public override GH_ObjectResponse RespondToMouseMove(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            PointF p = e.CanvasLocation;
            switch (_drag)
            {
                case DragMode.Resize:
                    Viewer.SetViewerSize(new SizeF(_dragStartSize.Width + (p.X - _dragStart.X), _dragStartSize.Height + (p.Y - _dragStart.Y)));
                    sender.Refresh();
                    return GH_ObjectResponse.Handled;

                case DragMode.Slider:
                    SetZoomFromSlider(p.X);
                    sender.Refresh();
                    return GH_ObjectResponse.Handled;

                case DragMode.Pan:
                    _pan = new PointF(_dragStartPan.X + (p.X - _dragStart.X), _dragStartPan.Y + (p.Y - _dragStart.Y));
                    if (Viewer.DisplayImage != null) ClampPan(Viewer.DisplayImage);
                    sender.Refresh();
                    return GH_ObjectResponse.Handled;
            }
            return base.RespondToMouseMove(sender, e);
        }

        public override GH_ObjectResponse RespondToMouseUp(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (_drag != DragMode.None)
            {
                _drag = DragMode.None;
                return GH_ObjectResponse.Release;
            }
            return base.RespondToMouseUp(sender, e);
        }

        public override GH_ObjectResponse RespondToMouseDoubleClick(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button == MouseButtons.Left && (_imageArea.Contains(e.CanvasLocation) || _slider.Contains(e.CanvasLocation)))
            {
                ResetView();
                sender.Refresh();
                return GH_ObjectResponse.Handled;
            }
            return base.RespondToMouseDoubleClick(sender, e);
        }
    }
}
