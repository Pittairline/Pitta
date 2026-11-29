using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;

namespace Pitta
{
    /// <summary>
    /// Saves every new image it receives as a numbered frame (frame_0000.png, frame_0001.png, …) while
    /// Record is on: for animations driven by a slider's Animate… or recorded while Extract Viewport is
    /// Live. Only new images are saved, so changing the other inputs never writes extra frames.
    /// </summary>
    public class Pitta_SaveSequence : GH_Component
    {
        private const string NextKey = "NextFrame";
        private const string SavedKey = "SavedFrames";

        private int _next;            // number of the next frame when counting
        private int _saved;           // frames saved since the last reset
        private object _lastImage;    // the image seen last time, so only new images are saved
        private string _lastPath;
        private string _folder;
        private string _sequence;     // folder and name of the current sequence; a new one starts at 0

        public Pitta_SaveSequence()
          : base("Save Sequence", "SaveSeq",
              "Saves each new image it receives as a numbered frame (frame_0000.png, frame_0001.png, …) while Record is on. " +
              "For animations: drive it with a slider's Animate…, or record while Extract Viewport is Live. Reset starts the numbering again at 0.",
              "Pitta", "Utility")
        {
        }

        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddGenericParameter("Image", "Img", "The image to save (Eto or System.Drawing bitmap)", GH_ParamAccess.item); // 0
            pManager.AddTextParameter("Folder", "Dir",
                "Folder for the frames; created if it does not exist. A relative path (e.g. frames) is placed next to this Grasshopper file. Another folder starts a new sequence at 0000", GH_ParamAccess.item); // 1
            pManager.AddTextParameter("Name", "Name", "File name before the frame number. Another name starts a new sequence at 0000", GH_ParamAccess.item, "frame"); // 2
            pManager.AddBooleanParameter("Record", "Rec", "Saves each new image while true. Use a toggle", GH_ParamAccess.item, false); // 3
            pManager.AddBooleanParameter("Reset", "Rst",
                "Starts the numbering again at 0. Use a button. Files are never deleted: new frames overwrite old ones with the same number", GH_ParamAccess.item, false); // 4
            pManager.AddIntegerParameter("Frame", "F",
                "Optional: the number to save each frame under, e.g. the animation slider. Without it, frames are numbered in the order they arrive", GH_ParamAccess.item); // 5
            pManager.AddIntegerParameter("Scale", "Sc", "Enlarges each frame by a whole factor with hard pixel edges: 1, 2, 4 or 8", GH_ParamAccess.item, 1); // 6
            pManager[5].Optional = true;

            if (pManager[6] is Param_Integer scale)
                foreach (int factor in ImageExport.SaveScales)
                    scale.AddNamedValue($"{factor}×", factor);
        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddTextParameter("Path", "Path", "The frame saved last", GH_ParamAccess.item);
            pManager.AddIntegerParameter("Frames", "N", "Frames saved since the last reset", GH_ParamAccess.item);
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            GH_ObjectWrapper wrapper = null;
            string folder = null, name = "frame";
            bool record = false, reset = false;
            int frame = 0, scale = 1;

            DA.GetData(0, ref wrapper);
            if (!DA.GetData(1, ref folder) || string.IsNullOrWhiteSpace(folder))
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Connect the folder to save the frames in.");
                return;
            }
            DA.GetData(2, ref name);
            DA.GetData(3, ref record);
            DA.GetData(4, ref reset);
            bool numbered = DA.GetData(5, ref frame);
            DA.GetData(6, ref scale);

            folder = DocumentPaths.Resolve(this, folder, out string problem);
            if (folder == null)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, problem);
                return;
            }
            _folder = folder;
            name = CleanName(name);
            if (scale < 1)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Scale must be 1 or more.");
                return;
            }
            if (numbered && frame < 0)
            {
                AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Frame must be 0 or more.");
                return;
            }

            // Another folder or name is another sequence: it starts at 0000. (After opening a file the
            // first solution only records the sequence, so the stored counter carries on.)
            string sequence = folder.Trim().TrimEnd('\\', '/') + "|" + name;
            bool newSequence = _sequence != null && !string.Equals(_sequence, sequence, StringComparison.OrdinalIgnoreCase);
            _sequence = sequence;

            if (reset || newSequence)
            {
                _next = 0;
                _saved = 0;
                _lastPath = null;
            }

            // Only an image that has not been seen before counts as a new frame
            object image = wrapper?.Value;
            bool isNew = image != null && !ReferenceEquals(image, _lastImage);
            _lastImage = image;

            if (record && isNew && !reset)
            {
                int number = numbered ? frame : _next;
                try
                {
                    Directory.CreateDirectory(folder);
                    string path = Path.Combine(folder, FileName(name, number));
                    _lastPath = ImageExport.Save(image, path, scale);
                    _saved++;
                    _next = number + 1;
                }
                catch (Exception ex)
                {
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Error, "Could not save the frame: " + ex.Message);
                }
            }

            if (!numbered) WarnAboutOldFrames(folder, name);

            Message = record
                ? "● REC" + (_lastPath != null ? " · " + Path.GetFileNameWithoutExtension(_lastPath) : string.Empty)
                : numbered ? "paused" : $"paused · next {_next.ToString("D4", CultureInfo.InvariantCulture)}";

            if (_lastPath != null) DA.SetData(0, _lastPath);
            DA.SetData(1, _saved);
        }

        private static string FileName(string name, int number) => $"{name}_{number.ToString("D4", CultureInfo.InvariantCulture)}.png";

        private static string CleanName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "frame";
            char[] invalid = Path.GetInvalidFileNameChars();
            return new string(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }

        /// <summary>
        /// Frames from an earlier take with the same name and a number at or above the next one would
        /// end up in the video, mixed with or after the new frames.
        /// </summary>
        private void WarnAboutOldFrames(string folder, string name)
        {
            if (!Directory.Exists(folder)) return;
            var pattern = new Regex("^" + Regex.Escape(name) + @"_(\d+)\.png$", RegexOptions.IgnoreCase);
            int older = 0;
            try
            {
                foreach (string file in Directory.EnumerateFiles(folder, name + "_*.png"))
                {
                    Match m = pattern.Match(Path.GetFileName(file));
                    if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= _next)
                        older++;
                }
            }
            catch (Exception)
            {
                return;   // an unreadable folder is reported when saving
            }

            if (older > 0)
                AddRuntimeMessage(GH_RuntimeMessageLevel.Warning,
                    $"The folder already holds {older} frame(s) named {name}_#### from {FileName(name, _next)} on, from an earlier take. " +
                    "New frames overwrite them one by one; any beyond the end of this take stay and would end up in the video. Move them, or use another Name.");
        }

        // ---------------------------------------------------------------- menu and file

        protected override void AppendAdditionalComponentMenuItems(ToolStripDropDown menu)
        {
            base.AppendAdditionalComponentMenuItems(menu);
            Menu_AppendSeparator(menu);
            Menu_AppendItem(menu, "Reset numbering", (s, e) =>
            {
                RecordUndoEvent("Reset Numbering");
                _next = 0;
                _saved = 0;
                _lastPath = null;
                ExpireSolution(true);
            });
            Menu_AppendItem(menu, "Open folder", (s, e) => OpenFolder(), Directory.Exists(_folder ?? string.Empty));
        }

        private void OpenFolder()
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + _folder + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Rhino.UI.Dialogs.ShowMessage("Could not open the folder: " + ex.Message, "Save Sequence");
            }
        }

        public override bool Write(GH_IWriter writer)
        {
            writer.SetInt32(NextKey, _next);
            writer.SetInt32(SavedKey, _saved);
            return base.Write(writer);
        }

        public override bool Read(GH_IReader reader)
        {
            if (reader.ItemExists(NextKey)) _next = reader.GetInt32(NextKey);
            if (reader.ItemExists(SavedKey)) _saved = reader.GetInt32(SavedKey);
            return base.Read(reader);
        }

        protected override System.Drawing.Bitmap Icon => IconLoader.Get("SaveSequence");

        public override Guid ComponentGuid => new Guid("4E8B2C71-9D3A-4F65-B0E2-7A1C5D93F846");
    }
}
