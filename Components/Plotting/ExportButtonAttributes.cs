using System;
using System.Drawing;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;

namespace Pitta
{
    public class ExportButtonAttributes : GH_ComponentAttributes
    {
        private RectangleF ButtonBounds;

        public ExportButtonAttributes(GH_Component owner) : base(owner)
        {
        }

        protected override void Layout()
        {
            base.Layout();
            RectangleF rec = this.Bounds;
            rec.Height += 24;
            this.Bounds = rec;

            ButtonBounds = new RectangleF(rec.X + 3, rec.Bottom - 24 + 3, rec.Width - 6, 24 - 6);
        }

        protected override void Render(GH_Canvas canvas, Graphics graphics, GH_CanvasChannel channel)
        {
            base.Render(canvas, graphics, channel);

            if (channel == GH_CanvasChannel.Objects)
            {
                // Instantiate a GH_Capsule targeted to our calculated ButtonBounds
                GH_Capsule button = GH_Capsule.CreateTextCapsule(ButtonBounds, ButtonBounds, GH_Palette.Black, "EXPORT .GCODE", 2, 0);
                button.Render(graphics, Selected, Owner.Locked, false);
                button.Dispose();
            }
        }

        public override GH_ObjectResponse RespondToMouseDown(GH_Canvas sender, GH_CanvasMouseEvent e)
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left)
            {
                if (ButtonBounds.Contains(e.CanvasLocation))
                {
                    if (Owner is Pitta_GCodeGenerator myComponent)
                    {
                        // Temporarily halt the Grasshopper solution engine layout pipeline
                        Grasshopper.Instances.ActiveCanvas.Document.ScheduleSolution(5, doc => 
                        {
                            myComponent.ExecuteExportDialog();
                        });
                        return GH_ObjectResponse.Handled;
                    }
                }
            }
            return base.RespondToMouseDown(sender, e);
        }
    }
}
