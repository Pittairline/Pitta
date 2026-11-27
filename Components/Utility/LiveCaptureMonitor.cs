using System;
using System.Globalization;

using Grasshopper.Kernel;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;

namespace Pitta
{
    /// <summary>
    /// Recaptures while the view changes: watches one viewport's camera (through Rhino's redraw events)
    /// and changes to Rhino objects, and expires the component at most every <see cref="IntervalSeconds"/>,
    /// with a final capture once the changes stop. Only active while Live is on.
    /// </summary>
    internal sealed class LiveCaptureMonitor : IDisposable
    {
        private const double IntervalSeconds = 0.2;

        private readonly GH_Component _owner;
        private Guid _viewportId;
        private string _signature;
        private DateTime _lastRequest = DateTime.MinValue;
        private Eto.Forms.UITimer _trailing;
        private bool _active;

        public LiveCaptureMonitor(GH_Component owner)
        {
            _owner = owner;
        }

        public bool IsActive => _active;

        /// <summary>Starts (or retargets) watching. The current camera counts as already captured.</summary>
        public void Watch(RhinoViewport viewport)
        {
            _viewportId = viewport.Id;
            _signature = Signature(viewport);
            if (_active) return;

            DisplayPipeline.DrawForeground += OnDrawForeground;
            RhinoDoc.AddRhinoObject += OnObjectChanged;
            RhinoDoc.DeleteRhinoObject += OnObjectChanged;
            RhinoDoc.ReplaceRhinoObject += OnObjectReplaced;
            RhinoDoc.ModifyObjectAttributes += OnAttributesChanged;
            _active = true;
        }

        public void Stop()
        {
            if (!_active) return;
            DisplayPipeline.DrawForeground -= OnDrawForeground;
            RhinoDoc.AddRhinoObject -= OnObjectChanged;
            RhinoDoc.DeleteRhinoObject -= OnObjectChanged;
            RhinoDoc.ReplaceRhinoObject -= OnObjectReplaced;
            RhinoDoc.ModifyObjectAttributes -= OnAttributesChanged;
            _trailing?.Stop();
            _active = false;
        }

        public void Dispose()
        {
            Stop();
            _trailing?.Dispose();
            _trailing = null;
        }

        private void OnDrawForeground(object sender, DrawEventArgs e)
        {
            RhinoViewport viewport = e.Viewport;
            if (viewport == null || viewport.Id != _viewportId) return;
            string signature = Signature(viewport);
            if (signature == _signature) return;   // a redraw without a camera change (e.g. our own capture)
            _signature = signature;
            Request();
        }

        private void OnObjectChanged(object sender, RhinoObjectEventArgs e) => Request();
        private void OnObjectReplaced(object sender, RhinoReplaceObjectEventArgs e) => Request();
        private void OnAttributesChanged(object sender, RhinoModifyObjectAttributesEventArgs e) => Request();

        private void Request()
        {
            double elapsed = (DateTime.UtcNow - _lastRequest).TotalSeconds;
            if (elapsed >= IntervalSeconds)
            {
                Fire();
                return;
            }

            // Too soon: capture once more when the interval is over, so the final view is always captured
            if (_trailing == null)
            {
                _trailing = new Eto.Forms.UITimer();
                _trailing.Elapsed += (s, a) => { _trailing.Stop(); Fire(); };
            }
            if (!_trailing.Started)
            {
                _trailing.Interval = Math.Max(0.01, IntervalSeconds - elapsed);
                _trailing.Start();
            }
        }

        private void Fire()
        {
            _trailing?.Stop();
            _lastRequest = DateTime.UtcNow;
            if (!_active || _owner.Locked) return;

            GH_Document doc = _owner.OnPingDocument();
            if (doc == null || !doc.Enabled) return;
            doc.ScheduleSolution(1, d => _owner.ExpireSolution(false));
        }

        private static string Signature(RhinoViewport v)
        {
            // The frustum catches zooming in parallel views, where the camera itself does not move
            v.GetFrustum(out double left, out double right, out double bottom, out double top, out double near, out double far);
            return string.Join("|",
                v.CameraLocation.ToString(), v.CameraDirection.ToString(), v.CameraUp.ToString(),
                v.Camera35mmLensLength.ToString("R", CultureInfo.InvariantCulture),
                v.IsParallelProjection ? "P" : "C", v.Size.Width.ToString(CultureInfo.InvariantCulture), v.Size.Height.ToString(CultureInfo.InvariantCulture),
                (right - left).ToString("R", CultureInfo.InvariantCulture), (top - bottom).ToString("R", CultureInfo.InvariantCulture));
        }
    }
}
