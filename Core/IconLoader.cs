using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace Pitta
{
    /// <summary>
    /// Loads the icons embedded from the Icons folder.
    /// Icons are looked up by file name without extension, e.g. "MultiDither".
    /// </summary>
    internal static class IconLoader
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();

        /// <summary>Returns the icon, or null if there is none (Grasshopper then shows its default icon).</summary>
        public static Bitmap Get(string name)
        {
            lock (Cache)
            {
                if (Cache.TryGetValue(name, out Bitmap cached))
                    return cached;

                Bitmap icon = null;
                using (Stream stream = typeof(IconLoader).Assembly.GetManifestResourceStream("Pitta.Icons." + name + ".png"))
                {
                    if (stream != null)
                    {
                        // Copy so the bitmap does not depend on the (disposed) stream
                        using (var image = new Bitmap(stream))
                            icon = new Bitmap(image);
                    }
                }

                Cache[name] = icon;
                return icon;
            }
        }
    }
}
