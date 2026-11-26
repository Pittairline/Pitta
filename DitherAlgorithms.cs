using System;
using System.Collections.Generic;

using Pitta.Algorithms;

namespace Pitta
{
    /// <summary>One algorithm offered by the Multi Dither component.</summary>
    public sealed class DitherAlgorithm
    {
        internal DitherAlgorithm(string name, string description, DiffusionKernel kernel, bool ordered = false)
        {
            Name = name;
            Description = description;
            Kernel = kernel;
            IsOrdered = ordered;
        }

        public string Name { get; }
        public string Description { get; }

        /// <summary>Kernel used for error diffusion (ignored for ordered dithering).</summary>
        public DiffusionKernel Kernel { get; }

        /// <summary>Ordered (Bayer) dithering, which uses the Level input.</summary>
        public bool IsOrdered { get; }

        /// <summary>True for the error-diffusion algorithms, which can use serpentine scanning.</summary>
        public bool UsesErrorDiffusion => !IsOrdered && Kernel != DiffusionKernel.Threshold;

        public string Category => IsOrdered ? "Ordered" : UsesErrorDiffusion ? "Error diffusion" : "No dithering";
    }

    /// <summary>
    /// Algorithms of the Multi Dither component. Files store the algorithm by name, so names must stay
    /// stable. The order is also the meaning of the integer Algorithm input, so only append at the end.
    /// </summary>
    public static class DitherAlgorithms
    {
        public static readonly IReadOnlyList<DitherAlgorithm> All = new List<DitherAlgorithm>
        {
            new DitherAlgorithm("Floyd-Steinberg", "The classic: fine, even grain", DiffusionKernel.FloydSteinberg),
            new DitherAlgorithm("Atkinson", "High contrast; spreads only 3/4 of the error, so highlights and shadows clip", DiffusionKernel.Atkinson),
            new DitherAlgorithm("Jarvis-Judice-Ninke", "Smooth, wide three-row spread", DiffusionKernel.JarvisJudiceNinke),
            new DitherAlgorithm("Stucki", "Like Jarvis-Judice-Ninke, slightly sharper", DiffusionKernel.Stucki),
            new DitherAlgorithm("Burkes", "Two-row variant of Stucki: clean and fast", DiffusionKernel.Burkes),
            new DitherAlgorithm("Sierra", "Smooth three-row spread", DiffusionKernel.Sierra),
            new DitherAlgorithm("Two-Row Sierra", "Lighter two-row version of Sierra", DiffusionKernel.TwoRowSierra),
            new DitherAlgorithm("Sierra Lite", "Minimal kernel, close to Floyd-Steinberg", DiffusionKernel.SierraLite),
            new DitherAlgorithm("Bayer", "Ordered dithering: a regular cross-hatch pattern; uses the Level input", DiffusionKernel.Threshold, ordered: true),
            new DitherAlgorithm("Threshold", "No dithering: every pixel becomes its nearest palette colour", DiffusionKernel.Threshold),
        }.AsReadOnly();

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
    }
}
