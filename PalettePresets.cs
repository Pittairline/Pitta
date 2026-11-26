using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace Pitta
{
    /// <summary>A named list of colours.</summary>
    public sealed class PalettePreset
    {
        public PalettePreset(string name, string description, params string[] hexColours)
        {
            Name = name;
            Description = description;

            var colours = new List<Color>(hexColours.Length);
            foreach (string hex in hexColours)
                colours.Add(FromHex(hex));
            Colours = colours.AsReadOnly();
        }

        public string Name { get; }
        public string Description { get; }
        public IReadOnlyList<Color> Colours { get; }

        private static Color FromHex(string hex)
        {
            string h = hex.TrimStart('#');
            int rgb = int.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
    }

    /// <summary>
    /// The built-in palettes of the Palette Presets component. Palettes meant for plotting
    /// include the paper colour, so dithering keeps empty areas empty and Dither to Plot can exclude it.
    /// Presets are saved in files by name, so names must stay stable; new presets can be added anywhere.
    /// </summary>
    public static class PalettePresets
    {
        public static readonly IReadOnlyList<PalettePreset> All = new List<PalettePreset>
        {
            new PalettePreset("Black & White", "Black ink on white paper",
                "#000000", "#FFFFFF"),
            new PalettePreset("Grayscale 4", "Four even grey levels",
                "#000000", "#555555", "#AAAAAA", "#FFFFFF"),
            new PalettePreset("Grayscale 8", "Eight even grey levels",
                "#000000", "#242424", "#494949", "#6D6D6D", "#929292", "#B6B6B6", "#DBDBDB", "#FFFFFF"),
            new PalettePreset("CMYK", "Cyan, magenta, yellow and black on white paper",
                "#00FFFF", "#FF00FF", "#FFFF00", "#000000", "#FFFFFF"),
            new PalettePreset("RGB", "Red, green and blue plus black and white",
                "#FF0000", "#00FF00", "#0000FF", "#000000", "#FFFFFF"),
            new PalettePreset("Fineliner Pens", "Black, red, blue and green pens on white paper",
                "#1A1A1A", "#D7263D", "#1B4F9C", "#2E8B57", "#FFFFFF"),
            new PalettePreset("Spot Inks", "Fluorescent pink, blue, yellow and black on cream paper",
                "#FF48B0", "#0078BF", "#FFE800", "#000000", "#F7F3E8"),
            new PalettePreset("Sepia", "Warm browns from dark to light",
                "#2B1D0E", "#704214", "#A67B5B", "#D8C3A5", "#F5EBDC"),
            new PalettePreset("Blueprint", "Blues on white",
                "#0B3D91", "#2F6FD6", "#A9C8F5", "#FFFFFF"),
            new PalettePreset("Sunset", "Deep purple to warm yellow",
                "#2D1E2F", "#8C2F39", "#E36414", "#F7B32B", "#FCE9C2"),
            new PalettePreset("Pastel", "Soft pastel tones on white",
                "#F8B4C4", "#B5D8EB", "#C9E4C5", "#FDF0B5", "#D9C2E9", "#FFFFFF"),
            new PalettePreset("Retro Green", "Four shades of green, like early handheld screens",
                "#0F380F", "#306230", "#8BAC0F", "#9BBC0F"),
            new PalettePreset("Retro CGA", "Black, cyan, magenta and white, like early PC graphics",
                "#000000", "#55FFFF", "#FF55FF", "#FFFFFF"),
        }.AsReadOnly();

        /// <summary>Index of the preset with this name (case-insensitive), or -1.</summary>
        public static int IndexOf(string name)
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }
    }
}
