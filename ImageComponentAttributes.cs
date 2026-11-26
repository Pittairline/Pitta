using System;
using System.Drawing;
using Grasshopper.GUI.Canvas;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Attributes;

namespace Pitta
{
    public class ImageComponentAttributes : GH_ComponentAttributes
    {
        public RectangleF ImageBounds { get; private set; }

        public ImageComponentAttributes(GH_Component owner) : base(owner) { }

        protected override void Layout()
        {
            base.Layout();

            // Expand bounds downwards to make room for thumbnail
            int imgSize = 100;
            RectangleF b = Bounds;

            ImageBounds = new RectangleF(b.X + 2, b.Bottom + 2, b.Width - 4, imgSize);

            b.Height += imgSize + 4;
            Bounds = b;
        }

        protected override void Render(GH_Canvas canvas, Graphics graphics, GH_CanvasChannel channel)
        {
            // Render default component box
            base.Render(canvas, graphics, channel);

            if (channel == GH_CanvasChannel.Objects)
            {
                // Commented out to prevent build errors since Thumbnail was removed from Sampler
                // var sampler = Owner as Pitta_DynamicImageSampler;
                // if (sampler != null && sampler.Thumbnail != null)
                // {
                //     graphics.DrawRectangle(Pens.Black, Rectangle.Round(ImageBounds));
                //     graphics.DrawImage(sampler.Thumbnail, ImageBounds);
                // }
            }
        }
    }
}
