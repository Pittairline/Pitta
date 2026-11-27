using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;

namespace Pitta
{
    /// <summary>
    /// Canvas UI of Extract Viewport Image: a panel with arrow buttons and the look name (click it to pick
    /// from the looks and Rhino's display modes), plus a line showing the kind, Live and preview state.
    /// </summary>
    public class ViewportExtractionAttributes : GH_ComponentAttributes
    {
        private const float MinWidth = 200f;
        private const float Margin = 3f;
        private const float Padding = 4f;
        private const float HeaderHeight = 18f;
        private const float SubtitleHeight = 12f;

        private RectangleF _panel;
        private RectangleF _leftArrow;
        private RectangleF _rightArrow;
        private RectangleF _nameBox;
        private RectangleF _subtitle;

        public ViewportExtractionAttributes(Pitta_Viewport_Extraction owner) : base(owner)
        {
        }

        private Pitta_Viewport_Extraction Capture => (Pitta_Viewport_Extraction)Owner;

        protected override void Layout()
        {
            Pivot = GH_Convert.ToPoint(Pivot);

            RectangleF box = LayoutComponentBox(Owner);
            LayoutInputParams(Owner, box);
            LayoutOutputParams(Owner, box);
            RectangleF bounds = LayoutBounds(Owner, box);
            if (bounds.Width < MinWidth)
            {
                box.Width += MinWidth - bounds.Width;
                LayoutInputParams(Owner, box);
                LayoutOutputParams(Owner, box);
                bounds = LayoutBounds(Owner, box);
            }
            m_innerBounds = box;

            float panelHeight = Padding + HeaderHeight + 2f + SubtitleHeight + Padding;
            _panel = new RectangleF(bounds.X + Margin, bounds.Bottom + 1f, bounds.Width - (2f * Margin), panelHeight);
            bounds.Height += panelHeight + Margin + 1f;
            Bounds = bounds;

            float innerX = _panel.X + Padding;
            float innerW = _panel.Width - (2f * Padding);
            float headerY = _panel.Y + Padding;
            _leftArrow = new RectangleF(innerX, headerY, HeaderHeight, HeaderHeight);
            _rightArrow = new RectangleF(innerX + innerW - HeaderHeight, headerY, HeaderHeight, HeaderHeight);
            _nameBox = RectangleF.FromLTRB(_leftArrow.Right + 2f, headerY, _rightArrow.Left - 2f, headerY + HeaderHeight);
            _subtitle = new RectangleF(innerX, headerY + HeaderHeight + 2f, innerW, SubtitleHeight);
        }

        private string SubtitleText
        {
            get
            {
                string text = Capture.Style.Kind;
                if (Capture.DocumentLights && !Capture.Style.IsDisplayed) text += " · doc lights";
                if (Capture.Live) text += " · live";
                if (Capture.PreviewInViewport) text += " · preview";
                return text;
            }
        }

        protected override void Render(GH_Canvas canvas, Graphics graphics, GH_CanvasChannel channel)
        {
            base.Render(canvas, graphics, channel);
            if (channel != GH_CanvasChannel.Objects) return;

            CanvasDrawing.DrawPanel(graphics, _panel);
            CanvasDrawing.DrawArrowButton(graphics, _leftArrow, true);
            CanvasDrawing.DrawArrowButton(graphics, _rightArrow, false);

            if (canvas.Viewport.Zoom >= 0.5f)
            {
                using (var center = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = StringFormatFlags.NoWrap,
                })
                using (var subtitleBrush = new SolidBrush(Color.FromArgb(95, 95, 95)))
                {
                    graphics.DrawString(Capture.Style.Name, GH_FontServer.StandardBold, Brushes.Black, _nameBox, center);
                    graphics.DrawString(SubtitleText, GH_FontServer.Small, subtitleBrush, _subtitle, center);
                }
            }

            if (Owner.Locked)
                CanvasDrawing.DrawLockedVeil(graphics, _panel);
        }

        public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button == MouseButtons.Left && !Owner.Locked)
            {
                PointF p = e.CanvasLocation;
                if (_leftArrow.Contains(p))
                {
                    Capture.StepStyle(-1);
                    return GH_ObjectResponse.Handled;
                }
                if (_rightArrow.Contains(p))
                {
                    Capture.StepStyle(+1);
                    return GH_ObjectResponse.Handled;
                }
                if (_nameBox.Contains(p) || _subtitle.Contains(p))
                {
                    var picker = new ContextMenuStrip();
                    FillStyleMenu(Capture, picker);
                    picker.Show(sender, e.ControlLocation);
                    return GH_ObjectResponse.Handled;
                }
            }
            return base.RespondToMouseDown(sender, e);
        }

        public override bool IsTooltipRegion(PointF canvasPoint)
        {
            return _panel.Contains(canvasPoint) || base.IsTooltipRegion(canvasPoint);
        }

        public override void SetupTooltip(PointF canvasPoint, GH_TooltipDisplayEventArgs e)
        {
            if (_panel.Contains(canvasPoint))
            {
                CaptureStyle style = Capture.Style;
                e.Title = style.Name;
                e.Text = style.Look != null
                    ? $"{style.Look.Description}\nSuits: {style.Look.Palette} palette, {style.Look.Algorithm}, {style.Look.Mapping} mapping"
                    : style.IsDisplayed ? "The viewport exactly as it is displayed." : "Rhino display mode, captured without grid and axes.";
                e.Description = "Click the name to choose a look or display mode, or use the arrows to step through them.";
                return;
            }
            base.SetupTooltip(canvasPoint, e);
        }

        /// <summary>As Displayed, the lo-fi looks, then a submenu with Rhino's display modes.</summary>
        internal static void FillStyleMenu(Pitta_Viewport_Extraction owner, ToolStrip menu)
        {
            List<CaptureStyle> all = CaptureStyle.All();
            ToolStripMenuItem modes = null;

            foreach (CaptureStyle style in all)
            {
                CaptureStyle s = style;
                bool current = s.Key == owner.Style.Key;
                var item = new ToolStripMenuItem(s.Name, null, (o, a) => owner.SetStyle(s)) { Checked = current };
                if (s.Look != null) item.ToolTipText = s.Look.Description;
                if (current) item.Font = new Font(item.Font, FontStyle.Bold);

                if (s.IsDisplayed)
                {
                    menu.Items.Add(item);
                    menu.Items.Add(new ToolStripSeparator());
                }
                else if (s.Look != null)
                {
                    menu.Items.Add(item);
                }
                else
                {
                    if (modes == null)
                    {
                        menu.Items.Add(new ToolStripSeparator());
                        modes = new ToolStripMenuItem("Rhino display modes");
                        menu.Items.Add(modes);
                    }
                    modes.DropDownItems.Add(item);
                    if (current) modes.Font = new Font(modes.Font, FontStyle.Bold);
                }
            }
        }
    }
}
