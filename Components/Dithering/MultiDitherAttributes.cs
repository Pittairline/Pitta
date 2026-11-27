using System.Drawing;
using System.Windows.Forms;

using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;

namespace Pitta
{
    /// <summary>
    /// Canvas UI of the Multi Dither component: a panel under the component with arrow buttons and the
    /// algorithm name (click it to pick from a list), plus a line saying what kind of algorithm it is.
    /// When the Algorithm input is connected, the panel shows the input's choice and the controls are inactive.
    /// </summary>
    public class MultiDitherAttributes : GH_ComponentAttributes
    {
        private const float MinWidth = 190f;
        private const float Margin = 3f;
        private const float Padding = 4f;
        private const float HeaderHeight = 18f;
        private const float SubtitleHeight = 12f;

        private RectangleF _panel;
        private RectangleF _leftArrow;
        private RectangleF _rightArrow;
        private RectangleF _nameBox;
        private RectangleF _subtitle;

        public MultiDitherAttributes(Pitta_MultiDither owner) : base(owner)
        {
        }

        private Pitta_MultiDither Dither => (Pitta_MultiDither)Owner;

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

        private string HeaderText =>
            Dither.InputAlgorithmCount > 1 ? $"{Dither.InputAlgorithmCount} algorithms" : Dither.EffectiveAlgorithm.Name;

        private string SubtitleText
        {
            get
            {
                if (Dither.InputAlgorithmCount > 1) return "Set by the Algorithm input";

                DitherAlgorithm algorithm = Dither.EffectiveAlgorithm;
                string text = algorithm.Category;
                if (algorithm.UsesErrorDiffusion && Dither.LastSerpentine) text += " · serpentine";
                if (Dither.LastMapping == Pitta.Algorithms.PaletteMapping.Ramp) text += " · ramp";
                if (Dither.AlgorithmFromInput) text += " · from input";
                return text;
            }
        }

        protected override void Render(GH_Canvas canvas, Graphics graphics, GH_CanvasChannel channel)
        {
            base.Render(canvas, graphics, channel);
            if (channel != GH_CanvasChannel.Objects) return;

            bool controlsEnabled = !Dither.AlgorithmFromInput;

            CanvasDrawing.DrawPanel(graphics, _panel);
            CanvasDrawing.DrawArrowButton(graphics, _leftArrow, true, controlsEnabled);
            CanvasDrawing.DrawArrowButton(graphics, _rightArrow, false, controlsEnabled);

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
                    graphics.DrawString(HeaderText, GH_FontServer.StandardBold, Brushes.Black, _nameBox, center);
                    graphics.DrawString(SubtitleText, GH_FontServer.Small, subtitleBrush, _subtitle, center);
                }
            }

            if (Owner.Locked)
                CanvasDrawing.DrawLockedVeil(graphics, _panel);
        }

        public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button == MouseButtons.Left && !Owner.Locked && !Dither.AlgorithmFromInput)
            {
                PointF p = e.CanvasLocation;

                if (_leftArrow.Contains(p))
                {
                    Dither.SetAlgorithm(Dither.SelectedIndex - 1);
                    return GH_ObjectResponse.Handled;
                }
                if (_rightArrow.Contains(p))
                {
                    Dither.SetAlgorithm(Dither.SelectedIndex + 1);
                    return GH_ObjectResponse.Handled;
                }
                if (_nameBox.Contains(p) || _subtitle.Contains(p))
                {
                    var picker = new ContextMenuStrip();
                    FillAlgorithmMenu(Dither, picker);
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
                DitherAlgorithm algorithm = Dither.EffectiveAlgorithm;
                e.Title = HeaderText;
                e.Text = Dither.InputAlgorithmCount > 1 ? "The Algorithm input supplies several algorithms." : $"{algorithm.Category}: {algorithm.Description}";
                e.Description = Dither.AlgorithmFromInput
                    ? "Chosen by the Algorithm input. Disconnect it to choose on the component."
                    : "Click the name to choose an algorithm, or use the arrows to step through them.";
                return;
            }
            base.SetupTooltip(canvasPoint, e);
        }

        /// <summary>Adds one menu item per algorithm, grouped by kind, with the canvas choice checked.</summary>
        internal static void FillAlgorithmMenu(Pitta_MultiDither owner, ToolStrip menu)
        {
            // Group by category in a fixed order; the list itself stays in Algorithm-input order
            foreach (string category in DitherAlgorithms.CategoryOrder)
            {
                bool first = true;
                for (int i = 0; i < DitherAlgorithms.All.Count; i++)
                {
                    int index = i;
                    DitherAlgorithm algorithm = DitherAlgorithms.All[i];
                    if (algorithm.Category != category) continue;

                    if (first && menu.Items.Count > 0)
                        menu.Items.Add(new ToolStripSeparator());
                    first = false;

                    bool current = index == owner.SelectedIndex;
                    var item = new ToolStripMenuItem(algorithm.Name, null, (s, a) => owner.SetAlgorithm(index))
                    {
                        Checked = current,
                        ToolTipText = $"{algorithm.Category}: {algorithm.Description}",
                    };
                    if (current)
                        item.Font = new Font(item.Font, FontStyle.Bold);

                    menu.Items.Add(item);
                }
            }

            if (owner.AlgorithmFromInput)
            {
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(new ToolStripMenuItem("(The Algorithm input currently decides)") { Enabled = false });
            }
        }
    }
}
