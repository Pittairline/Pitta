using System;
using System.Collections.Generic;
using System.Linq;

using Rhino.Display;

namespace Pitta
{
    /// <summary>
    /// Shows a capture style in the real Rhino viewport without creating or changing any display mode.
    /// A display hook changes the drawing settings of each frame of that one viewport, at the start of
    /// the frame; the display mode itself stays untouched. When the style needs another base mode (e.g.
    /// a shaded look in a wireframe viewport), the viewport is switched to that existing mode and
    /// switched back when the preview stops.
    /// </summary>
    /// <remarks>
    /// Display modes are stored in Rhino's settings, which running Rhino instances of the same version
    /// share; a temporary display mode would spread to other instances and could come back after it was
    /// deleted. That is why the preview never creates one.
    /// </remarks>
    internal sealed class ViewportPreviewMode
    {
        /// <summary>Name of the temporary display mode used by test builds before this preview.</summary>
        public const string LegacyModeName = "Pitta Preview (temporary)";

        private RhinoView _view;
        private Guid _viewportId = Guid.Empty;
        private Action<DisplayPipelineAttributes> _configure;
        private bool _hooked;

        // The viewport's own display mode, while the preview has switched it to another one
        private Guid _originalModeId = Guid.Empty;
        private Guid _switchedToModeId = Guid.Empty;

        public bool IsShown => _hooked;

        /// <summary>Shows (or updates) the preview in a view; <paramref name="configure"/> changes each frame's settings.</summary>
        public void Show(RhinoView view, Guid baseModeId, Action<DisplayPipelineAttributes> configure)
        {
            if (_view != view)
            {
                Hide();
                _view = view;
                _viewportId = view.ActiveViewport.Id;
            }
            _configure = configure;

            RhinoViewport viewport = view.ActiveViewport;
            if (baseModeId != Guid.Empty && viewport.DisplayMode.Id != baseModeId)
            {
                DisplayModeDescription mode = DisplayModeDescription.GetDisplayMode(baseModeId);
                if (mode != null)
                {
                    if (_originalModeId == Guid.Empty) _originalModeId = viewport.DisplayMode.Id;
                    viewport.DisplayMode = mode;
                    _switchedToModeId = baseModeId;
                }
            }

            if (!_hooked)
            {
                DisplayPipeline.CalculateBoundingBox += OnFrameStart;
                _hooked = true;
            }
            view.Redraw();
        }

        /// <summary>Stops the preview and gives the viewport back its own display mode.</summary>
        public void Hide()
        {
            if (_hooked)
            {
                DisplayPipeline.CalculateBoundingBox -= OnFrameStart;
                _hooked = false;
            }
            _configure = null;

            if (_view != null)
            {
                try
                {
                    RhinoViewport viewport = _view.ActiveViewport;
                    // Only switch back if the user has not picked another mode in the meantime
                    if (_originalModeId != Guid.Empty && viewport != null && viewport.DisplayMode.Id == _switchedToModeId)
                    {
                        DisplayModeDescription original = DisplayModeDescription.GetDisplayMode(_originalModeId);
                        if (original != null) viewport.DisplayMode = original;
                    }
                    _view.Redraw();
                }
                catch (Exception)
                {
                    // The view may already be closed
                }
            }
            _view = null;
            _viewportId = Guid.Empty;
            _originalModeId = Guid.Empty;
            _switchedToModeId = Guid.Empty;
        }

        // The earliest stage of a frame: lighting, shadows, background and objects are drawn after it
        private void OnFrameStart(object sender, CalculateBoundingBoxEventArgs e)
        {
            Action<DisplayPipelineAttributes> configure = _configure;
            if (configure == null || e.Viewport == null || e.Viewport.Id != _viewportId) return;
            try
            {
                DisplayPipelineAttributes attributes = e.Display.DisplayPipelineAttributes;
                if (attributes != null) configure(attributes);
            }
            catch (Exception)
            {
                // Never break the viewport's drawing
            }
        }

        /// <summary>
        /// Deletes display modes named <see cref="LegacyModeName"/>, left behind by test builds that
        /// previewed through a temporary display mode. Called when Pitta loads.
        /// </summary>
        public static void RemoveLeftovers()
        {
            List<DisplayModeDescription> leftovers = DisplayModeDescription.GetDisplayModes()
                .Where(m => m.EnglishName == LegacyModeName)
                .ToList();
            foreach (DisplayModeDescription mode in leftovers)
                DisplayModeDescription.DeleteDisplayMode(mode.Id);
        }
    }
}
