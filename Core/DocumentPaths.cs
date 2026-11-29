using System;
using System.IO;

using Grasshopper.Kernel;

namespace Pitta
{
    /// <summary>
    /// File and folder paths typed into components. A relative path (e.g. images\photo.png) is read
    /// from the folder of the Grasshopper file, so a definition keeps working when it is moved or
    /// shared together with its files. Environment variables such as %USERPROFILE% are expanded.
    /// </summary>
    internal static class DocumentPaths
    {
        /// <summary>The full path, or null with the reason in <paramref name="problem"/>.</summary>
        public static string Resolve(IGH_DocumentObject owner, string path, out string problem)
        {
            problem = null;
            if (string.IsNullOrWhiteSpace(path))
            {
                problem = "No path given.";
                return null;
            }

            string expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            try
            {
                if (Path.IsPathRooted(expanded)) return Path.GetFullPath(expanded);

                string file = owner?.OnPingDocument()?.FilePath;
                if (string.IsNullOrEmpty(file))
                {
                    problem = $"\"{path}\" is relative to the Grasshopper file's folder: save the file first, or use a full path.";
                    return null;
                }
                return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), expanded));
            }
            catch (Exception ex)
            {
                problem = $"Not a valid path: {path} ({ex.Message})";
                return null;
            }
        }
    }
}
