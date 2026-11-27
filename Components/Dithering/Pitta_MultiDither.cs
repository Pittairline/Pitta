using System;
using System.Collections.Generic;
using System.Windows.Forms;

using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using Pitta.Algorithms;

namespace Pitta
{
    /// <summary>
    /// Dithering with a choice of algorithms. The algorithm is chosen on the component (arrows, or click
    /// its name) or with the optional Algorithm input, which takes precedence when connected.
    /// </summary>
    public class Pitta_MultiDither : ImageOutputComponent
    {
        private const string AlgorithmNameKey = "AlgorithmName";
        private const string AlgorithmIndexKey = "AlgorithmIndex";
        private const int MaxBayerLevel = 6;

        private int _algorithmIndex;                                  // chosen on the canvas
        private readonly List<int> _inputAlgorithms = new List<int>(); // set by the Algorithm input in the last solution
        private bool _lastSerpentine;
        private PaletteMapping _lastMapping = PaletteMapping.Nearest;

        public Pitta_MultiDither()
          : base("Multi Dither", "Dither",
              "Dithers a bitmap with a choice of algorithms. Choose the algorithm on the component (arrows, or click its name) or with the optional Algorithm input.",
              "Pitta", "Dithering")
        {
        }

        public override GH_Exposure Exposure => GH_Exposure.primary;

        public override void CreateAttributes()
        {
            m_attributes = new MultiDitherAttributes(this);
        }

        /// <summary>Index of the algorithm chosen on the canvas.</summary>
        public int SelectedIndex => _algorithmIndex;

        /// <summary>True when the Algorithm input decided the algorithm in the last solution.</summary>
        public bool AlgorithmFromInput => _inputAlgorithms.Count > 0;

        /// <summary>Number of different algorithms the Algorithm input asked for in the last solution.</summary>
        public int InputAlgorithmCount => _inputAlgorithms.Count;

        /// <summary>The algorithm that is actually used (the input's, if connected).</summary>
        public DitherAlgorithm EffectiveAlgorithm => DitherAlgorithms.All[AlgorithmFromInput ? _inputAlgorithms[0] : _algorithmIndex];

        /// <summary>Serpentine setting of the last solution, for the canvas label.</summary>
        public bool LastSerpentine => _lastSerpentine;

        /// <summary>Palette mapping of the last solution, for the canvas label.</summary>
        public PaletteMapping LastMapping => _lastMapping;

        /// <summary>Selects an algorithm on the canvas (wrapping around at both ends) and recomputes. Undoable.</summary>
        public void SetAlgorithm(int index)
        {
            int count = DitherAlgorithms.All.Count;
            int wrapped = ((index % count) + count) % count;
            if (wrapped == _algorithmIndex) return;

            RecordUndoEvent("Dither Algorithm");
            _algorithmIndex = wrapped;
            ExpireSolution(true);
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Set to true to run the image processing", GH_ParamAccess.item, false); // 0
            pManager.AddGenericParameter("Bitmap", "Bmp", "The image that the dithering should run on (Eto or System.Drawing bitmap)", GH_ParamAccess.item); // 1
            pManager.AddColourParameter("Palette", "Plt", "The colour palette. If omitted, black and white is used", GH_ParamAccess.list); // 2
            pManager.AddNumberParameter("Scale", "Sc", "Image scale before dithering: 0.1 = 10% of the original resolution, 1.0 = original", GH_ParamAccess.item, 0.1); // 3
            pManager.AddIntegerParameter("Level", "ByL", "Bayer only: size of the threshold matrix, 1 = 2x2 ... 4 = 16x16 (max 6). Right-click for presets", GH_ParamAccess.item, 2); // 4
            pManager.AddBooleanParameter("Serpentine", "Srp", "Error diffusion only: process every other row right to left, which reduces diagonal streaks", GH_ParamAccess.item, false); // 5
            pManager.AddIntegerParameter("Algorithm", "Alg", "Optional. Overrides the algorithm chosen on the component. Right-click for the list; a list of values dithers with each", GH_ParamAccess.item); // 6
            pManager.AddIntegerParameter("Mapping", "Map", "How colours map onto the palette: 0 = Nearest colour, 1 = Ramp (palette sorted dark to light, brightness dithered along it; best for colourful palettes on grey images). Right-click for options", GH_ParamAccess.item, 0); // 7

            pManager[2].Optional = true;
            pManager[6].Optional = true;

            var mapping = (Param_Integer)pManager[7];
            mapping.AddNamedValue("Nearest", (int)PaletteMapping.Nearest);
            mapping.AddNamedValue("Ramp", (int)PaletteMapping.Ramp);

            var level = (Param_Integer)pManager[4];
            level.AddNamedValue("2x2", 1);
            level.AddNamedValue("4x4", 2);
            level.AddNamedValue("8x8", 3);
            level.AddNamedValue("16x16", 4);

            var algorithm = (Param_Integer)pManager[6];
            for (int i = 0; i < DitherAlgorithms.All.Count; i++)
                algorithm.AddNamedValue(DitherAlgorithms.All[i].Name, i);
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The dithered image." + ImageOutputNote, GH_ParamAccess.item); // 0
            pManager.AddTextParameter("Algorithm", "Alg", "Name of the algorithm used", GH_ParamAccess.item); // 1
        }

        protected override void BeforeSolveInstance()
        {
            _inputAlgorithms.Clear();
            base.BeforeSolveInstance();
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            // Read the Algorithm input first, so the canvas shows what is used even while Run is false
            int inputAlgorithm = -1;
            if (DA.GetData(6, ref inputAlgorithm))
            {
                if (inputAlgorithm < 0 || inputAlgorithm >= DitherAlgorithms.All.Count)
                {
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, $"Algorithm must be between 0 and {DitherAlgorithms.All.Count - 1}. Right-click the input for the list.");
                    return;
                }
                if (!_inputAlgorithms.Contains(inputAlgorithm))
                    _inputAlgorithms.Add(inputAlgorithm);
            }
            DitherAlgorithm algorithm = inputAlgorithm >= 0 ? DitherAlgorithms.All[inputAlgorithm] : DitherAlgorithms.All[_algorithmIndex];

            bool serpentine = false;
            DA.GetData(5, ref serpentine);
            _lastSerpentine = serpentine;

            int mappingValue = 0;
            DA.GetData(7, ref mappingValue);
            if (mappingValue != (int)PaletteMapping.Nearest && mappingValue != (int)PaletteMapping.Ramp)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Mapping must be 0 (Nearest) or 1 (Ramp).");
                return;
            }
            var mapping = (PaletteMapping)mappingValue;
            _lastMapping = mapping;

            bool run = false;
            DA.GetData(0, ref run);
            if (!run)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Set Run to true to process the image.");
                return;
            }

            GH_ObjectWrapper imageWrapper = null;
            List<System.Drawing.Color> sysPalette = new List<System.Drawing.Color>();
            double scale = 0.1;
            int bayerLevel = 2;

            if (!DA.GetData(1, ref imageWrapper)) return;
            DA.GetDataList(2, sysPalette);
            DA.GetData(3, ref scale);
            DA.GetData(4, ref bayerLevel);

            // Point out inputs that have no effect with this algorithm
            if (!algorithm.IsOrdered && Params.Input[4].SourceCount > 0)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Level only applies to Bayer.");
            if (serpentine && !algorithm.UsesErrorDiffusion)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Remark, "Serpentine only applies to the error diffusion algorithms.");

            Eto.Drawing.Bitmap inputBmp = ImagePipelineUtils.ExtractEtoBitmap(imageWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));
            if (inputBmp == null) return;

            scale = Math.Max(0.01, scale);
            if (bayerLevel > MaxBayerLevel)
            {
                if (algorithm.IsOrdered)
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, $"Level was limited to {MaxBayerLevel}.");
                bayerLevel = MaxBayerLevel;
            }
            bayerLevel = Math.Max(1, bayerLevel);

            List<Eto.Drawing.Color> palette = ImagePipelineUtils.ValidatePalette(sysPalette);

            Eto.Drawing.Bitmap dithered;
            using (Eto.Drawing.Bitmap scaledBmp = ImagePipelineUtils.ScaleBitmap(inputBmp, scale))
            {
                dithered = DitherAlgorithms.Apply(algorithm, scaledBmp, palette, 1 << bayerLevel, serpentine, mapping);
            }

            SetImageOutput(DA, 0, dithered);
            DA.SetData(1, algorithm.Name);
        }

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendSeparator(menu);
            ToolStripMenuItem algorithms = Menu_AppendItem(menu, "Algorithm");
            MultiDitherAttributes.FillAlgorithmMenu(this, algorithms.DropDown);
        }

        public override bool Write(GH_IWriter writer)
        {
            // Saved by name so files keep the right algorithm if more are added
            writer.SetString(AlgorithmNameKey, DitherAlgorithms.All[_algorithmIndex].Name);
            writer.SetInt32(AlgorithmIndexKey, _algorithmIndex);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            int index = -1;
            if (reader.ItemExists(AlgorithmNameKey))
                index = DitherAlgorithms.IndexOf(reader.GetString(AlgorithmNameKey));
            if (index < 0 && reader.ItemExists(AlgorithmIndexKey))
                index = reader.GetInt32(AlgorithmIndexKey);

            _algorithmIndex = (index >= 0 && index < DitherAlgorithms.All.Count) ? index : 0;
            return base.Read(reader);
        }

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("MultiDither");

        public override Guid ComponentGuid => new Guid("5A7E2C91-D48B-4F3A-B6E1-93C0F2A47D18");
    }
}
