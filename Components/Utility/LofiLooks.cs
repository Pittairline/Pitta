using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;

using Pitta.Algorithms;
using Rhino.Display;

namespace Pitta
{
    /// <summary>
    /// A lo-fi capture look: a base display mode plus display changes that apply only to the capture,
    /// and the palette, dithering algorithm and palette mapping that suit it.
    /// </summary>
    public sealed class LofiLook
    {
        internal LofiLook(string name, string description, Guid baseModeId, string palette, string algorithm,
            PaletteMapping mapping, Action<DisplayPipelineAttributes> apply)
        {
            Name = name;
            Description = description;
            BaseModeId = baseModeId;
            Palette = palette;
            Algorithm = algorithm;
            Mapping = mapping;
            Apply = apply;
        }

        public string Name { get; }
        public string Description { get; }
        public Guid BaseModeId { get; }

        /// <summary>Name of the matching preset in <see cref="PalettePresets"/>.</summary>
        public string Palette { get; }

        /// <summary>Name of the suggested algorithm in <see cref="DitherAlgorithms"/>.</summary>
        public string Algorithm { get; }

        public PaletteMapping Mapping { get; }

        /// <summary>Changes the (copied) display settings for this look.</summary>
        public Action<DisplayPipelineAttributes> Apply { get; }
    }

    /// <summary>
    /// The built-in lo-fi looks: high contrast, flat, harsh, digital. Files store the look by name.
    /// </summary>
    public static class LofiLooks
    {
        private static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

        public static readonly IReadOnlyList<LofiLook> All = new List<LofiLook>
        {
            new LofiLook("1-Bit", "Stark white objects on black, hard shadows, thick black edges",
                DisplayModeDescription.ShadedId, "Black & White", "Atkinson", PaletteMapping.Nearest, a =>
                {
                    a.SetFill(C(0, 0, 0));
                    DisplayTweaks.ObjectColour(a, C(255, 255, 255));
                    DisplayTweaks.Lighting(a, "DefaultLighting");
                    a.AmbientLightingColor = C(0, 0, 0);
                    DisplayTweaks.Shadows(a, true, C(0, 0, 0));
                    DisplayTweaks.Edges(a, C(0, 0, 0), 3);
                }),
            new LofiLook("Photocopy", "Blown-out paper white, crushed black shadows and heavy outlines",
                DisplayModeDescription.ShadedId, "Grayscale 4", "White Noise", PaletteMapping.Ramp, a =>
                {
                    a.SetFill(C(255, 255, 255));
                    DisplayTweaks.ObjectColour(a, C(240, 240, 240));
                    DisplayTweaks.Finish(a, shine: 0);
                    DisplayTweaks.Lighting(a, "DefaultLighting");
                    a.AmbientLightingColor = C(40, 40, 40);
                    DisplayTweaks.Shadows(a, true, C(0, 0, 0));
                    DisplayTweaks.Edges(a, C(0, 0, 0), 4);
                }),
            new LofiLook("Blueprint", "Deep blue ground, pale blue forms, crisp white edges",
                DisplayModeDescription.ShadedId, "Blueprint", "Scanlines", PaletteMapping.Ramp, a =>
                {
                    a.SetFill(C(11, 61, 145));
                    DisplayTweaks.ObjectColour(a, C(120, 165, 235));
                    DisplayTweaks.Finish(a, shine: 0);
                    DisplayTweaks.Lighting(a, "DefaultLighting");
                    a.AmbientLightingColor = C(11, 40, 110);
                    DisplayTweaks.Shadows(a, true, C(6, 30, 80));
                    DisplayTweaks.Edges(a, C(255, 255, 255), 2);
                }),
            new LofiLook("Phosphor", "One harsh green light on black, like an old monochrome monitor",
                DisplayModeDescription.ShadedId, "Retro Green", "Bayer", PaletteMapping.Ramp, a =>
                {
                    a.SetFill(C(0, 0, 0));
                    DisplayTweaks.ObjectColour(a, C(175, 220, 60));
                    DisplayTweaks.Lighting(a, "DefaultLighting");
                    a.AmbientLightingColor = C(0, 0, 0);
                    DisplayTweaks.Shadows(a, true, C(0, 0, 0));
                    DisplayTweaks.Edges(a, C(15, 56, 15), 2);
                }),
            new LofiLook("CGA", "Cyan forms shading into black, white highlights, magenta outlines",
                DisplayModeDescription.ShadedId, "Retro CGA", "Bayer", PaletteMapping.Nearest, a =>
                {
                    a.SetFill(C(0, 0, 0));
                    DisplayTweaks.ObjectColour(a, C(85, 255, 255));
                    DisplayTweaks.Lighting(a, "DefaultLighting");
                    a.AmbientLightingColor = C(0, 0, 0);
                    DisplayTweaks.Shadows(a, true, C(0, 0, 0));
                    DisplayTweaks.Edges(a, C(255, 85, 255), 4);
                }),
            new LofiLook("Heat", "Hot orange forms glowing out of a dark purple ground",
                DisplayModeDescription.ShadedId, "Sunset", "Blue Noise", PaletteMapping.Ramp, a =>
                {
                    a.SetFill(C(45, 30, 47));
                    DisplayTweaks.ObjectColour(a, C(247, 160, 50));
                    DisplayTweaks.Lighting(a, "DefaultLighting");
                    a.AmbientLightingColor = C(140, 40, 50);
                    DisplayTweaks.Shadows(a, true, C(45, 30, 47));
                    DisplayTweaks.Edges(a, C(45, 30, 47), 2);
                }),
            new LofiLook("Riso", "Object colours on cream paper with hard black shadows",
                DisplayModeDescription.ShadedId, "Spot Inks", "Clustered Dot", PaletteMapping.Nearest, a =>
                {
                    a.SetFill(C(247, 243, 232));
                    DisplayTweaks.OwnObjectColours(a);
                    DisplayTweaks.Finish(a, shine: 0);
                    DisplayTweaks.Lighting(a, "DefaultLighting");
                    a.AmbientLightingColor = C(90, 90, 90);
                    DisplayTweaks.Shadows(a, true, C(0, 0, 0));
                    DisplayTweaks.Edges(a, C(0, 0, 0), 2);
                }),
        }.AsReadOnly();

        /// <summary>Index of the look with this name (case-insensitive), or -1.</summary>
        public static int IndexOf(string name)
        {
            for (int i = 0; i < All.Count; i++)
                if (string.Equals(All[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }
    }

    /// <summary>
    /// Display settings used by the looks. Settings that only newer Rhino versions have (Rhino 9 and
    /// recent Rhino 8 releases) are set by name when present and skipped otherwise.
    /// </summary>
    internal static class DisplayTweaks
    {
        /// <summary>
        /// No grid, grid axes or world axes. The world axes icon also follows a per-viewport flag, which
        /// <see cref="ViewportCapture"/> switches off around the capture.
        /// </summary>
        public static void CleanView(DisplayPipelineAttributes a)
        {
            a.ViewSpecificAttributes.DrawGrid = false;
            a.ViewSpecificAttributes.DrawGridAxes = false;
            a.ViewSpecificAttributes.DrawWorldAxes = false;
            a.ShowIsoCurves = false;
            Set(a, "ShowLights", false);
        }

        /// <summary>
        /// Draws all objects in one colour. Rhino 9 takes it from the front material (Diffuse with
        /// OverrideObjectColor); older versions from ObjectColor. Both are set.
        /// </summary>
        public static void ObjectColour(DisplayPipelineAttributes a, Color colour)
        {
            a.UseCustomObjectColor = true;
            a.ObjectColor = colour;
            object front = Get(a, "FrontMaterial");
            if (front != null)
            {
                Set(front, "Diffuse", colour);
                Set(front, "OverrideObjectColor", true);
            }
        }

        /// <summary>Objects keep their own colours.</summary>
        public static void OwnObjectColours(DisplayPipelineAttributes a)
        {
            a.UseCustomObjectColor = false;
            object front = Get(a, "FrontMaterial");
            if (front != null) Set(front, "OverrideObjectColor", false);
        }

        /// <summary>The one colour all objects are drawn in, or null when they keep their own.</summary>
        public static Color? CustomObjectColour(DisplayPipelineAttributes a)
        {
            object front = Get(a, "FrontMaterial");
            if (front != null && Get(front, "OverrideObjectColor") is bool overrides)
                return overrides && Get(front, "Diffuse") is Color diffuse ? diffuse : (Color?)null;
            return a.UseCustomObjectColor ? a.ObjectColor : (Color?)null;
        }

        /// <summary>
        /// Surface finish (Rhino 9 front material): <paramref name="shine"/> 0 is matte; unlit draws the
        /// flat object colour without any shading.
        /// </summary>
        public static void Finish(DisplayPipelineAttributes a, double? shine = null, bool unlit = false)
        {
            object front = Get(a, "FrontMaterial");
            if (front == null) return;
            if (shine.HasValue) Set(front, "Shine", shine.Value);
            if (unlit) Set(front, "DisableLighting", true);
        }

        /// <summary>Surface, SubD and curve edges in one colour and thickness (pixels).</summary>
        public static void Edges(DisplayPipelineAttributes a, Color? colour, int thickness)
        {
            a.ShowSurfaceEdges = true;
            a.ShowTangentEdges = false;
            a.SurfaceEdgeThickness = thickness;
            a.ShowCurves = true;
            a.CurveThickness = thickness;
            Set(a, "ShowSubDEdges", true);
            foreach (string kind in new[] { "SubDSmoothInteriorEdge", "SubDCreaseInteriorEdge", "SubDBoundaryEdge" })
                Set(a, kind + "Thickness", (float)thickness);

            if (colour.HasValue)
            {
                a.UseSingleCurveColor = true;
                a.CurveColor = colour.Value;
                Set(a, "SurfaceEdgeColorUsage", "SingleColorForAll");
                Set(a, "SurfaceEdgeColor", colour.Value);
                Set(a, "SurfaceNakedEdgeColorUsage", "SingleColorForAll");
                Set(a, "SurfaceNakedEdgeColor", colour.Value);
                foreach (string kind in new[] { "SubDSmoothInteriorEdge", "SubDCreaseInteriorEdge", "SubDBoundaryEdge" })
                {
                    Set(a, kind + "ColorUsage", "SingleColorForAll");
                    Set(a, kind + "Color", colour.Value);
                }
            }
        }

        /// <summary>Hard, full-strength cast shadows.</summary>
        public static void Shadows(DisplayPipelineAttributes a, bool on, Color colour)
        {
            a.CastShadows = on;
            a.ShadowColor = colour;
            Set(a, "ShadowsOn", on);
            Set(a, "ShadowIntensity", 100);
            Set(a, "ShadowEdgeBlur", 0.0);
            Set(a, "ShadowSoftEdgeQuality", 1);   // 0 gives speckled shadow edges
        }

        /// <summary>Lighting scheme by name: None, DefaultLighting, SceneLighting, CustomLighting, AmbientOcclusion.</summary>
        public static void Lighting(DisplayPipelineAttributes a, string scheme) => Set(a, "LightingScheme", scheme);

        /// <summary>Reads a property by name, or null if this Rhino version does not have it.</summary>
        public static object Get(object target, string property)
        {
            PropertyInfo p = target.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
            if (p == null || !p.CanRead || p.GetIndexParameters().Length > 0) return null;
            try
            {
                return p.GetValue(target);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Sets a property by name if this Rhino version has it; enum values are given by name.</summary>
        public static bool Set(object target, string property, object value)
        {
            PropertyInfo p = target.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
            if (p == null || !p.CanWrite) return false;
            try
            {
                object converted;
                if (p.PropertyType.IsEnum)
                    converted = value is string s ? Enum.Parse(p.PropertyType, s) : Enum.ToObject(p.PropertyType, value);
                else if (p.PropertyType.IsInstanceOfType(value))
                    converted = value;
                else
                    converted = Convert.ChangeType(value, p.PropertyType);
                p.SetValue(target, converted);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
