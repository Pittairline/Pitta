using System;
using System.Windows.Forms;

using GH_IO.Serialization;
using Grasshopper.Kernel;

namespace Pitta
{
    /// <summary>
    /// Outputs one of the built-in colour palettes. The palette is chosen on the component itself:
    /// with the arrow buttons, by clicking the palette name or swatches, or from the right-click menu.
    /// </summary>
    public class Pitta_PalettePresets : GH_Component
    {
        private const string PresetNameKey = "PresetName";
        private const string PresetIndexKey = "PresetIndex";

        private int _presetIndex;

        public Pitta_PalettePresets()
          : base("Palette Presets", "Palette",
              "Ready-made colour palettes for the dithering and halftone components. Choose a palette with the arrows, by clicking its name or swatches, or from the right-click menu.",
              "Pitta", "Dithering")
        {
        }

        public override GH_Exposure Exposure => GH_Exposure.primary;

        public override void CreateAttributes()
        {
            m_attributes = new PalettePresetAttributes(this);
        }

        /// <summary>Index of the selected preset in <see cref="PalettePresets.All"/>.</summary>
        public int PresetIndex => _presetIndex;

        public PalettePreset Preset => PalettePresets.All[_presetIndex];

        /// <summary>Selects a preset (wrapping around at both ends) and recomputes. Undoable.</summary>
        public void SetPreset(int index)
        {
            int count = PalettePresets.All.Count;
            int wrapped = ((index % count) + count) % count;
            if (wrapped == _presetIndex) return;

            RecordUndoEvent("Palette Preset");
            _presetIndex = wrapped;

            // The number of swatch rows can change, so the component has to be laid out again.
            Attributes?.ExpireLayout();
            ExpireSolution(true);
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddColourParameter("Palette", "Plt", "The colours of the selected palette. Connect to the Palette input of a dithering or halftone component.", GH_ParamAccess.list);
            pManager.AddTextParameter("Name", "N", "Name of the selected palette", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            PalettePreset preset = Preset;
            DA.SetDataList(0, preset.Colours);
            DA.SetData(1, preset.Name);
        }

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendSeparator(menu);
            ToolStripMenuItem presets = Menu_AppendItem(menu, "Palette Preset");
            PalettePresetAttributes.FillPresetMenu(this, presets.DropDown);
        }

        public override bool Write(GH_IWriter writer)
        {
            // Saved by name so files keep the right palette if presets are added or reordered.
            writer.SetString(PresetNameKey, Preset.Name);
            writer.SetInt32(PresetIndexKey, _presetIndex);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            int index = -1;
            if (reader.ItemExists(PresetNameKey))
                index = PalettePresets.IndexOf(reader.GetString(PresetNameKey));
            if (index < 0 && reader.ItemExists(PresetIndexKey))
                index = reader.GetInt32(PresetIndexKey);

            _presetIndex = (index >= 0 && index < PalettePresets.All.Count) ? index : 0;
            Attributes?.ExpireLayout();
            return base.Read(reader);
        }

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("PalettePresets");

        public override Guid ComponentGuid => new Guid("8F3A6C2E-5B7D-4E91-A2C4-6D18F0B93E57");
    }
}
