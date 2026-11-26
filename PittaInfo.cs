using Grasshopper.Kernel;
using System;
using System.Drawing;
using System.Reflection;

namespace Pitta
{
    public class PittaInfo : GH_AssemblyInfo
    {
        public override string Name => "Pitta";

        //Return a 24x24 pixel bitmap to represent this GHA library.
        public override Bitmap Icon => IconLoader.Get("Plugin24");

        //Return a short string describing the purpose of this GHA library.
        public override string Description =>
            "Image-to-plot toolkit: dithering, halftoning, image sampling, pen-plotter path optimisation and G-code export.";

        public override Guid Id => new Guid("25023fd7-ae12-4024-ae38-fd1641f67e15");

        //Return a string identifying you or your company.
        public override string AuthorName => "Luis Pitterlein";

        //Return a string representing your preferred contact details.
        public override string AuthorContact => "luis@pitterlein.de";

        //Return a string representing the version, e.g. "0.1.0-beta". Comes from <Version> in Pitta.csproj.
        public override string Version => InformationalVersion;

        public override string AssemblyVersion => InformationalVersion;

        private static string InformationalVersion =>
            typeof(PittaInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(PittaInfo).Assembly.GetName().Version.ToString();
    }
}
