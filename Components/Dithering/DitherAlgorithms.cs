using System;
using System.Collections.Generic;

using Pitta.Algorithms;

namespace Pitta
{
    public enum DitherKind
    {
        /// <summary>Error diffusion with a kernel; can use serpentine scanning.</summary>
        ErrorDiffusion,

        /// <summary>Bayer ordered dithering; uses the Level input.</summary>
        Bayer,

        /// <summary>Ordered dithering with another threshold pattern (blue noise, dots, lines, noise).</summary>
        Pattern,

        /// <summary>No dithering: nearest palette colour.</summary>
        Threshold,
    }

    /// <summary>One algorithm offered by the Multi Dither component.</summary>
    public sealed class DitherAlgorithm
    {
        internal DitherAlgorithm(string name, string description, DitherKind kind, DiffusionKernel kernel = DiffusionKernel.Threshold, OrderedPattern pattern = OrderedPattern.BlueNoise)
        {
            Name = name;
            Description = description;
            Kind = kind;
            Kernel = kernel;
            Pattern = pattern;
        }

        public string Name { get; }
        public string Description { get; }
        public DitherKind Kind { get; }

        /// <summary>Kernel used for error diffusion (and Threshold).</summary>
        public DiffusionKernel Kernel { get; }

        /// <summary>Threshold pattern for <see cref="DitherKind.Pattern"/>.</summary>
        public OrderedPattern Pattern { get; }

        /// <summary>Bayer dithering, which uses the Level input.</summary>
        public bool IsOrdered => Kind == DitherKind.Bayer;

        /// <summary>True for the error-diffusion algorithms, which can use serpentine scanning.</summary>
        public bool UsesErrorDiffusion => Kind == DitherKind.ErrorDiffusion;

        public string Category
        {
            get
            {
                switch (Kind)
                {
                    case DitherKind.ErrorDiffusion: return "Error diffusion";
                    case DitherKind.Threshold: return "No dithering";
                    case DitherKind.Pattern:
                        return Pattern == OrderedPattern.BlueNoise || Pattern == OrderedPattern.WhiteNoise ? "Noise" : "Ordered";
                    default: return "Ordered";
                }
            }
        }
    }

    /// <summary>
    /// Algorithms of the Multi Dither component. Files store the algorithm by name, so names must stay
    /// stable. The order is also the meaning of the integer Algorithm input, so only append at the end.
    /// Menus group the algorithms by <see cref="DitherAlgorithm.Category"/> in <see cref="CategoryOrder"/>.
    /// </summary>
    public static class DitherAlgorithms
    {
        public static readonly IReadOnlyList<DitherAlgorithm> All = new List<DitherAlgorithm>
        {
            new DitherAlgorithm("Floyd-Steinberg", "The classic: fine, even grain", DitherKind.ErrorDiffusion, DiffusionKernel.FloydSteinberg),
            new DitherAlgorithm("Atkinson", "High contrast; spreads only 3/4 of the error, so highlights and shadows clip", DitherKind.ErrorDiffusion, DiffusionKernel.Atkinson),
            new DitherAlgorithm("Jarvis-Judice-Ninke", "Smooth, wide three-row spread", DitherKind.ErrorDiffusion, DiffusionKernel.JarvisJudiceNinke),
            new DitherAlgorithm("Stucki", "Like Jarvis-Judice-Ninke, slightly sharper", DitherKind.ErrorDiffusion, DiffusionKernel.Stucki),
            new DitherAlgorithm("Burkes", "Two-row variant of Stucki: clean and fast", DitherKind.ErrorDiffusion, DiffusionKernel.Burkes),
            new DitherAlgorithm("Sierra", "Smooth three-row spread", DitherKind.ErrorDiffusion, DiffusionKernel.Sierra),
            new DitherAlgorithm("Two-Row Sierra", "Lighter two-row version of Sierra", DitherKind.ErrorDiffusion, DiffusionKernel.TwoRowSierra),
            new DitherAlgorithm("Sierra Lite", "Minimal kernel, close to Floyd-Steinberg", DitherKind.ErrorDiffusion, DiffusionKernel.SierraLite),
            new DitherAlgorithm("Bayer", "A regular cross-hatch pattern; uses the Level input", DitherKind.Bayer),
            new DitherAlgorithm("Threshold", "Every pixel becomes its nearest palette colour", DitherKind.Threshold),
            new DitherAlgorithm("Blue Noise", "Fine, even, organic grain without a visible grid; stable when the view moves", DitherKind.Pattern, pattern: OrderedPattern.BlueNoise),
            new DitherAlgorithm("Clustered Dot", "Round dots that grow with darkness, like a newspaper halftone", DitherKind.Pattern, pattern: OrderedPattern.ClusteredDot),
            new DitherAlgorithm("White Noise", "A random threshold per pixel: gritty, analog noise", DitherKind.Pattern, pattern: OrderedPattern.WhiteNoise),
            new DitherAlgorithm("Scanlines", "Horizontal lines that thicken with darkness", DitherKind.Pattern, pattern: OrderedPattern.Scanlines),
            new DitherAlgorithm("Diagonal Hatch", "Diagonal lines that thicken with darkness", DitherKind.Pattern, pattern: OrderedPattern.DiagonalHatch),
        }.AsReadOnly();

        /// <summary>Order in which categories are listed in menus.</summary>
        public static readonly IReadOnlyList<string> CategoryOrder = new[] { "Error diffusion", "Ordered", "Noise", "No dithering" };

        /// <summary>Index of the algorithm with this name (case-insensitive), or -1.</summary>
        public static int IndexOf(string name)
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        /// <summary>Runs the algorithm on a 32bpp bitmap.</summary>
        public static Eto.Drawing.Bitmap Apply(DitherAlgorithm algorithm, Eto.Drawing.Bitmap bitmap, List<Eto.Drawing.Color> palette,
            int bayerDimension, bool serpentine, PaletteMapping mapping)
        {
            switch (algorithm.Kind)
            {
                case DitherKind.Bayer:
                    return Bayer.ProcessBayerDitheringEto(bitmap, bayerDimension, palette, mapping);
                case DitherKind.Pattern:
                    return OrderedDither.Process(bitmap, palette, algorithm.Pattern, mapping);
                default:
                    return ErrorDiffusion.Process(bitmap, palette, algorithm.Kernel, serpentine && algorithm.UsesErrorDiffusion, mapping);
            }
        }
    }
}
