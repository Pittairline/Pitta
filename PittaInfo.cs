using Grasshopper;
using Grasshopper.Kernel;
using System;
using System.Drawing;

namespace Pitta
{
    public class PittaInfo : GH_AssemblyInfo
    {
        public override string Name => "Pitta";

        //Return a 24x24 pixel bitmap to represent this GHA library.
        public override Bitmap Icon => null;

        //Return a short string describing the purpose of this GHA library.
        public override string Description => "";

        public override Guid Id => new Guid("25023fd7-ae12-4024-ae38-fd1641f67e15");

        //Return a string identifying you or your company.
        public override string AuthorName => "Luis Pitterlein";

        //Return a string representing your preferred contact details.
        public override string AuthorContact => "luis@pitterlein.de";

        //Return a string representing the version.  This returns the same version as the assembly.
        public override string AssemblyVersion => GetType().Assembly.GetName().Version.ToString();
    }
}