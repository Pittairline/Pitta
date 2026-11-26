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
            return GH_LoadingInstruction.Proceed;
        }
    }
}
