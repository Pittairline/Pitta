using Grasshopper;
using Grasshopper.Kernel;

namespace Pitta
{
    /// <summary>Runs once when Grasshopper loads Pitta: sets the icon and symbol of the Pitta tab.</summary>
    public class PittaPriority : GH_AssemblyPriority
    {
        public override GH_LoadingInstruction PriorityLoad()
        {
            Instances.ComponentServer.AddCategoryIcon("Pitta", IconLoader.Get("Plugin16"));
            Instances.ComponentServer.AddCategorySymbolName("Pitta", 'P');

            // Remove temporary display modes left behind by earlier test builds of the viewport preview
            try
            {
                ViewportPreviewMode.RemoveLeftovers();
            }
            catch (System.Exception)
            {
                // Never block loading the plugin over this
            }
            return GH_LoadingInstruction.Proceed;
        }
    }
}
