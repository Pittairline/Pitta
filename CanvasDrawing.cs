using System.Drawing;
using System.Drawing.Drawing2D;

namespace Pitta
{
    /// <summary>Small drawing helpers shared by the custom component UIs on the canvas.</summary>
    internal static class CanvasDrawing
    {
        public static readonly Color PanelFill = Color.FromArgb(250, 250, 250);
        public static readonly Color PanelEdge = Color.FromArgb(110, 110, 110);

        public static GraphicsPath RoundedRectangle(RectangleF r, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>Light rounded panel used under components for custom controls.</summary>
        public static void DrawPanel(Graphics g, RectangleF r)
        {
            using (GraphicsPath path = RoundedRectangle(r, 3f))
            using (var fill = new SolidBrush(PanelFill))
            using (var edge = new Pen(PanelEdge))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }
        }

        /// <summary>Grey veil over a panel, used while the component is disabled.</summary>
        public static void DrawLockedVeil(Graphics g, RectangleF r)
        {
            using (GraphicsPath path = RoundedRectangle(r, 3f))
            using (var veil = new SolidBrush(Color.FromArgb(140, 200, 200, 200)))
            {
                g.FillPath(veil, path);
            }
        }

        /// <summary>Small rounded button with a left or right pointing triangle.</summary>
        public static void DrawArrowButton(Graphics g, RectangleF r, bool pointsLeft, bool enabled = true)
        {
            using (GraphicsPath path = RoundedRectangle(r, 3f))
            using (var fill = new SolidBrush(enabled ? Color.FromArgb(225, 225, 225) : Color.FromArgb(238, 238, 238)))
            using (var edge = new Pen(enabled ? Color.FromArgb(130, 130, 130) : Color.FromArgb(185, 185, 185)))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }

            float cx = r.X + (r.Width / 2f);
            float cy = r.Y + (r.Height / 2f);
            float s = r.Height * 0.22f;
            PointF[] triangle = pointsLeft
                ? new[] { new PointF(cx - s, cy), new PointF(cx + (s * 0.8f), cy - (s * 1.2f)), new PointF(cx + (s * 0.8f), cy + (s * 1.2f)) }
                : new[] { new PointF(cx + s, cy), new PointF(cx - (s * 0.8f), cy - (s * 1.2f)), new PointF(cx - (s * 0.8f), cy + (s * 1.2f)) };

            using (var arrow = new SolidBrush(enabled ? Color.FromArgb(60, 60, 60) : Color.FromArgb(170, 170, 170)))
            {
                g.FillPolygon(arrow, triangle);
            }
        }
    }
}
