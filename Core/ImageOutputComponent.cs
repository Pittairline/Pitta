using System;
using System.Windows.Forms;

using GH_IO.Serialization;
using Grasshopper.Kernel;

namespace Pitta
{
    /// <summary>
    /// Base class for components that output an image.
    /// Images are output as Eto.Drawing.Bitmap by default. The component's right-click
    /// menu switches the output to System.Drawing.Bitmap; the choice is saved with the file.
    /// </summary>
    public abstract class ImageOutputComponent : GH_Component
    {
        private const string OutputSystemBitmapKey = "OutputSystemBitmap";

        /// <summary>Appended to image output descriptions so users know about the menu option.</summary>
        protected const string ImageOutputNote =
            " Eto.Drawing.Bitmap by default; right-click the component to output System.Drawing.Bitmap instead.";

        private bool _outputSystemBitmap;

        protected ImageOutputComponent(string name, string nickname, string description, string category, string subCategory)
            : base(name, nickname, description, category, subCategory)
        {
        }

        /// <summary>True to output System.Drawing.Bitmap instead of Eto.Drawing.Bitmap.</summary>
        public bool OutputSystemBitmap
        {
            get => _outputSystemBitmap;
            set
            {
                _outputSystemBitmap = value;
                Message = value ? "System.Drawing" : null;
            }
        }

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendSeparator(menu);
            ToolStripMenuItem item = Menu_AppendItem(menu, "Output System.Drawing.Bitmap", OnToggleOutputType, true, _outputSystemBitmap);
            item.ToolTipText = "Output images as System.Drawing.Bitmap instead of Eto.Drawing.Bitmap.";
        }

        private void OnToggleOutputType(object sender, EventArgs e)
        {
            RecordUndoEvent("Image Output Type");
            OutputSystemBitmap = !OutputSystemBitmap;
            ExpireSolution(true);
        }

        /// <summary>Sets an image output, converting to System.Drawing.Bitmap when requested.</summary>
        protected void SetImageOutput(IGH_DataAccess DA, int index, Eto.Drawing.Bitmap image)
        {
            if (image == null) return;
            if (_outputSystemBitmap)
                DA.SetData(index, ImagePipelineUtils.ConvertToSystemBitmap(image));
            else
                DA.SetData(index, image);
        }

        /// <summary>Sets an image output, converting to Eto.Drawing.Bitmap unless System output is requested.</summary>
        protected void SetImageOutput(IGH_DataAccess DA, int index, System.Drawing.Bitmap image)
        {
            if (image == null) return;
            if (_outputSystemBitmap)
                DA.SetData(index, image);
            else
                DA.SetData(index, Rhino.UI.EtoExtensions.ToEto(image));
        }

        public override bool Write(GH_IWriter writer)
        {
            writer.SetBoolean(OutputSystemBitmapKey, _outputSystemBitmap);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            if (reader.ItemExists(OutputSystemBitmapKey))
                OutputSystemBitmap = reader.GetBoolean(OutputSystemBitmapKey);
            return base.Read(reader);
        }
    }
}
