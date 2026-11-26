using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;

namespace Pitta
{
    /// <summary>
    /// Canvas UI of the Palette Presets component: a panel under the component with arrow
    /// buttons, the palette name (click it to pick from a list) and one swatch per colour.
    /// </summary>
    public class PalettePresetAttributes : GH_ComponentAttributes
    {
        private const float MinWidth = 180f;
        private const float Margin = 3f;        // between the capsule edge and the panel
        private const float Padding = 4f;       // inside the panel
        private const float HeaderHeight = 18f;
        private const float SwatchHeight = 18f;
        private const float SwatchGap = 2f;
        private const int SwatchesPerRow = 8;

        private static readonly Size MenuSwatchSize = new Size(64, 14);
        private static readonly Dictionary<string, Bitmap> MenuSwatchCache = new Dictionary<string, Bitmap>();

        private RectangleF _panel;
        private RectangleF _leftArrow;
        private RectangleF _rightArrow;
        private RectangleF _nameBox;
        private RectangleF _swatchArea;
        private readonly List<RectangleF> _swatches = new List<RectangleF>();

        public PalettePresetAttributes(Pitta_PalettePresets owner) : base(owner)
        {
        }

        private Pitta_PalettePresets PaletteOwner => (Pitta_PalettePresets)Owner;

        protected override void Layout()
        {
            Pivot = GH_Convert.ToPoint(Pivot);

            // Standard component layout, widened so the palette panel has room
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

            // Palette panel below the component body
            int count = PaletteOwner.Preset.Colours.Count;
            int perRow = Math.Min(count, SwatchesPerRow);
            int rows = (count + SwatchesPerRow - 1) / SwatchesPerRow;
            float swatchBlock = (rows * SwatchHeight) + ((rows - 1) * SwatchGap);
            float panelHeight = Padding + HeaderHeight + Padding + swatchBlock + Padding;

            _panel = new RectangleF(bounds.X + Margin, bounds.Bottom + 1f, bounds.Width - (2f * Margin), panelHeight);
            bounds.Height += panelHeight + Margin + 1f;
            Bounds = bounds;

            float innerX = _panel.X + Padding;
            float innerW = _panel.Width - (2f * Padding);
            float headerY = _panel.Y + Padding;

            _leftArrow = new RectangleF(innerX, headerY, HeaderHeight, HeaderHeight);
            _rightArrow = new RectangleF(innerX + innerW - HeaderHeight, headerY, HeaderHeight, HeaderHeight);
            _nameBox = RectangleF.FromLTRB(_leftArrow.Right + 2f, headerY, _rightArrow.Left - 2f, headerY + HeaderHeight);

            float swatchTop = headerY + HeaderHeight + Padding;
            _swatchArea = new RectangleF(innerX, swatchTop, innerW, swatchBlock);

            _swatches.Clear();
            float cellW = (innerW - ((perRow - 1) * SwatchGap)) / perRow;
            for (int i = 0; i < count; i++)
            {
                int row = i / perRow;
                int col = i % perRow;
                _swatches.Add(new RectangleF(
                    innerX + (col * (cellW + SwatchGap)),
                    swatchTop + (row * (SwatchHeight + SwatchGap)),
                    cellW,
                    SwatchHeight));
            }
        }

        protected override void Render(GH_Canvas canvas, Graphics graphics, GH_CanvasChannel channel)
        {
            base.Render(canvas, graphics, channel);
            if (channel != GH_CanvasChannel.Objects) return;

            PalettePreset preset = PaletteOwner.Preset;

            CanvasDrawing.DrawPanel(graphics, _panel);
            CanvasDrawing.DrawArrowButton(graphics, _leftArrow, true);
            CanvasDrawing.DrawArrowButton(graphics, _rightArrow, false);

            // Text is unreadable when zoomed far out; skip it there like Grasshopper does
            if (canvas.Viewport.Zoom >= 0.5f)
            {
                using (var format = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter,
                    FormatFlags = StringFormatFlags.NoWrap,
                })
                {
                    graphics.DrawString(preset.Name, GH_FontServer.StandardBold, Brushes.Black, _nameBox, format);
                }
            }

            using (var edge = new Pen(Color.FromArgb(70, 70, 70)))
            {
                for (int i = 0; i < _swatches.Count && i < preset.Colours.Count; i++)
                {
                    RectangleF r = _swatches[i];
                    using (var fill = new SolidBrush(preset.Colours[i]))
                    {
                        graphics.FillRectangle(fill, r);
                    }
                    graphics.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height);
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
                    PaletteOwner.SetPreset(PaletteOwner.PresetIndex - 1);
                    return GH_ObjectResponse.Handled;
                }
                if (_rightArrow.Contains(p))
                {
                    PaletteOwner.SetPreset(PaletteOwner.PresetIndex + 1);
                    return GH_ObjectResponse.Handled;
                }
                if (_nameBox.Contains(p) || _swatchArea.Contains(p))
                {
                    var picker = new ContextMenuStrip();
                    FillPresetMenu(PaletteOwner, picker);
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
            PalettePreset preset = PaletteOwner.Preset;

            for (int i = 0; i < _swatches.Count && i < preset.Colours.Count; i++)
            {
                if (_swatches[i].Contains(canvasPoint))
                {
                    Color c = preset.Colours[i];
                    e.Title = $"{preset.Name}: colour {i + 1} of {preset.Colours.Count}";
                    e.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}   (R {c.R}, G {c.G}, B {c.B})";
                    e.Description = "Click to choose another palette.";
                    return;
                }
            }

            if (_panel.Contains(canvasPoint))
            {
                e.Title = preset.Name;
                e.Text = $"{preset.Description} ({preset.Colours.Count} colours)";
                e.Description = "Click the name to choose a palette, or use the arrows to step through them.";
                return;
            }

            base.SetupTooltip(canvasPoint, e);
        }

        /// <summary>Adds one menu item per preset, with a colour strip and the current one checked.</summary>
        internal static void FillPresetMenu(Pitta_PalettePresets owner, ToolStrip menu)
        {
            menu.ImageScalingSize = MenuSwatchSize;

            for (int i = 0; i < PalettePresets.All.Count; i++)
            {
                int index = i;
                PalettePreset preset = PalettePresets.All[i];
                bool current = index == owner.PresetIndex;

                var item = new ToolStripMenuItem(preset.Name, GetMenuSwatch(preset), (s, a) => owner.SetPreset(index))
                {
                    Checked = current,
                    ToolTipText = $"{preset.Description} ({preset.Colours.Count} colours)",
                };
                if (current)
                    item.Font = new Font(item.Font, FontStyle.Bold);

                menu.Items.Add(item);
            }
        }

        private static Bitmap GetMenuSwatch(PalettePreset preset)
        {
            lock (MenuSwatchCache)
            {
                if (MenuSwatchCache.TryGetValue(preset.Name, out Bitmap cached))
                    return cached;

                var bmp = new Bitmap(MenuSwatchSize.Width, MenuSwatchSize.Height);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    int n = preset.Colours.Count;
                    float w = (float)MenuSwatchSize.Width / n;
                    for (int i = 0; i < n; i++)
                    {
                        using (var brush = new SolidBrush(preset.Colours[i]))
                        {
                            g.FillRectangle(brush, i * w, 0f, w + 1f, MenuSwatchSize.Height);
                        }
                    }
                    using (var edge = new Pen(Color.FromArgb(90, 90, 90)))
                    {
                        g.DrawRectangle(edge, 0, 0, MenuSwatchSize.Width - 1, MenuSwatchSize.Height - 1);
                    }
                }

                MenuSwatchCache[preset.Name] = bmp;
                return bmp;
            }
        }

    }
}
