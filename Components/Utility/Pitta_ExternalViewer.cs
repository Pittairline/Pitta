using System;
using System.Collections.Generic;

using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

namespace Pitta
{
    public class Pitta_ExternalViewer : GH_Component
    {
        private ViewerWindow _viewerWindow;

        /// <summary>
        /// Initializes a new instance of the Pitta_ExternalViewer class.
        /// </summary>
        public Pitta_ExternalViewer()
          : base("External Viewer", "ViewExt",
              "Opens a new window to live view a Bitmap",
              "Pitta", "Utility")
        {
        }

        /// <summary>
        /// Registers all the input parameters for this component.
        /// </summary>
        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {
            pManager.AddBooleanParameter("Run", "Run", "Use a button to launch the window viewer", GH_ParamAccess.item, false);
            pManager.AddGenericParameter("Bitmap", "Bmp", "The Bitmap to be viewed", GH_ParamAccess.item);

        }

        /// <summary>
        /// Registers all the output parameters for this component.
        /// </summary>
        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
        }

        protected override void SolveInstance(IGH_DataAccess DA)
        {
            bool run = false;
            GH_ObjectWrapper bitmapWrapper = null;

            if (!DA.GetData(0, ref run)) return;
            if (!DA.GetData(1, ref bitmapWrapper)) return;

            bool isWindowOpen = IsOpen(_viewerWindow);

            // Do nothing if we aren't instructed to run and the window is already closed
            if (!run && !isWindowOpen)
                return;

            var etoBmp = ImagePipelineUtils.ExtractEtoBitmap(bitmapWrapper, msg => AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, msg));

            if (etoBmp != null)
            {
                Eto.Drawing.Bitmap displayBmp = null;
                using (var ms = new System.IO.MemoryStream())
                {
                    etoBmp.Save(ms, Eto.Drawing.ImageFormat.Png);
                    ms.Position = 0;
                    displayBmp = new Eto.Drawing.Bitmap(ms);
                }

                Rhino.RhinoApp.InvokeOnUiThread((Action)(() =>
                {
                    if (!IsOpen(_viewerWindow))
                    {
                        if (run)
                        {
                            _viewerWindow = new ViewerWindow();
                            _viewerWindow.Owner = Rhino.UI.RhinoEtoApp.MainWindow;
                            _viewerWindow.Show();
                            _viewerWindow.UpdateImage(displayBmp);
                        }
                        else
                        {
                            // Edge case: window was closed right before we hit the UI thread
                            displayBmp.Dispose();
                        }
                    }
                    else
                    {
                        _viewerWindow.UpdateImage(displayBmp);
                        
                        // Bring window to front if the user explicitly clicked "Run" again
                        if (run)
                        {
                            _viewerWindow.BringToFront();
                        }
                    }
                }));
            }
        }

        /// <summary>
        /// Closes the viewer window when the component is deleted from the canvas.
        /// </summary>
        public override void RemovedFromDocument(GH_Document document)
        {
            CloseViewer();
            base.RemovedFromDocument(document);
        }

        /// <summary>
        /// Closes the viewer window when the Grasshopper document that owns the component is closed.
        /// </summary>
        public override void DocumentContextChanged(GH_Document document, GH_DocumentContext context)
        {
            if (context == GH_DocumentContext.Close)
            {
                CloseViewer();
            }
            base.DocumentContextChanged(document, context);
        }

        private void CloseViewer()
        {
            ViewerWindow window = _viewerWindow;
            _viewerWindow = null;
            if (window == null) return;

            Rhino.RhinoApp.InvokeOnUiThread((Action)(() =>
            {
                if (IsOpen(window))
                {
                    window.Close();
                }
            }));
        }

        // Eto does not dispose a Form when it is closed, so IsDisposed alone cannot tell
        // whether the user closed the window; the window records that itself.
        private static bool IsOpen(ViewerWindow window) => window != null && !window.IsDisposed && !window.IsClosed;

        /// <summary>
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon => IconLoader.Get("ExternalViewer");

        /// <summary>
        /// Gets the unique ID for this component. Do not change this ID after release.
        /// </summary>
        public override Guid ComponentGuid
        {
            get { return new Guid("0BC39E2E-E39C-4365-BC10-DED0DD3C5CBD"); }
        }

        private class ViewerWindow : Eto.Forms.Form
        {
            private Eto.Forms.Drawable _drawable;
            private Eto.Drawing.Bitmap _currentImage;
            private float _zoom = -1f;
            private Eto.Drawing.PointF _panOffset = new Eto.Drawing.PointF(0, 0);
            private bool _isPanning = false;
            private Eto.Drawing.PointF _lastMouse;

            public ViewerWindow()
            {
                Title = "Pitta External Viewer";
                ClientSize = new Eto.Drawing.Size(800, 600);
                
                var saveCommand = new Eto.Forms.Command { MenuText = "Save Image...", Shortcut = Eto.Forms.Keys.Control | Eto.Forms.Keys.S };
                saveCommand.Executed += (sender, e) => SaveImage();

                // Save size: whole-number enlargement with hard pixel edges
                var saveSize = new Eto.Forms.ButtonMenuItem { Text = "Save Size" };
                Eto.Forms.RadioMenuItem group = null;
                foreach (int factor in ImageExport.SaveScales)
                {
                    int f = factor;
                    var item = new Eto.Forms.RadioMenuItem(group) { Text = $"{f}×", Checked = f == 1 };
                    item.Click += (s, e) => _saveScale = f;
                    group = group ?? item;
                    saveSize.Items.Add(item);
                }

                Menu = new Eto.Forms.MenuBar
                {
                    Items =
                    {
                        new Eto.Forms.ButtonMenuItem { Text = "&File", Items = { saveCommand, saveSize } }
                    }
                };
                
                _drawable = new Eto.Forms.Drawable();
                _drawable.Paint += (sender, e) =>
                {
                    if (_currentImage != null && _drawable.Width > 0 && _drawable.Height > 0)
                    {
                        e.Graphics.ImageInterpolation = Eto.Drawing.ImageInterpolation.None;
                        e.Graphics.PixelOffsetMode = Eto.Drawing.PixelOffsetMode.Half;

                        float currentZoom = _zoom;
                        if (currentZoom < 0)
                        {
                            float scaleX = (float)_drawable.Width / _currentImage.Width;
                            float scaleY = (float)_drawable.Height / _currentImage.Height;
                            currentZoom = Math.Min(scaleX, scaleY);
                        }

                        float newWidth = _currentImage.Width * currentZoom;
                        float newHeight = _currentImage.Height * currentZoom;

                        float x = (_drawable.Width - newWidth) / 2f + _panOffset.X;
                        float y = (_drawable.Height - newHeight) / 2f + _panOffset.Y;

                        e.Graphics.DrawImage(_currentImage, new Eto.Drawing.RectangleF(x, y, newWidth, newHeight));
                    }
                };

                _drawable.MouseWheel += (s, e) =>
                {
                    if (_currentImage == null) return;
                    
                    if (_zoom < 0)
                    {
                        float scaleX = (float)_drawable.Width / _currentImage.Width;
                        float scaleY = (float)_drawable.Height / _currentImage.Height;
                        _zoom = Math.Min(scaleX, scaleY);
                    }

                    float oldZoom = _zoom;
                    if (e.Delta.Height > 0 || e.Delta.Width > 0) _zoom *= 1.15f;
                    else if (e.Delta.Height < 0 || e.Delta.Width < 0) _zoom /= 1.15f;

                    float mouseX = e.Location.X - _drawable.Width / 2f;
                    float mouseY = e.Location.Y - _drawable.Height / 2f;
                    
                    float zoomRatio = _zoom / oldZoom;
                    _panOffset.X = mouseX - (mouseX - _panOffset.X) * zoomRatio;
                    _panOffset.Y = mouseY - (mouseY - _panOffset.Y) * zoomRatio;

                    _drawable.Invalidate();
                    e.Handled = true;
                };

                _drawable.MouseDown += (s, e) =>
                {
                    if (e.Buttons == Eto.Forms.MouseButtons.Primary || e.Buttons == Eto.Forms.MouseButtons.Middle)
                    {
                        _isPanning = true;
                        _lastMouse = e.Location;
                    }
                };

                _drawable.MouseMove += (s, e) =>
                {
                    if (_isPanning)
                    {
                        _panOffset.X += e.Location.X - _lastMouse.X;
                        _panOffset.Y += e.Location.Y - _lastMouse.Y;
                        _lastMouse = e.Location;
                        _drawable.Invalidate();
                    }
                };

                _drawable.MouseUp += (s, e) =>
                {
                    _isPanning = false;
                };

                _drawable.MouseDoubleClick += (s, e) =>
                {
                    _zoom = -1f;
                    _panOffset = new Eto.Drawing.PointF(0, 0);
                    _drawable.Invalidate();
                };

                Content = _drawable;
            }

            private void SaveImage()
            {
                if (_currentImage == null) return;

                var dialog = new Eto.Forms.SaveFileDialog();
                dialog.Title = "Save Image";
                dialog.Filters.Add(new Eto.Forms.FileFilter("PNG Image", ".png"));
                dialog.Filters.Add(new Eto.Forms.FileFilter("JPEG Image", ".jpg", ".jpeg"));
                dialog.Filters.Add(new Eto.Forms.FileFilter("Bitmap Image", ".bmp"));
                
                if (dialog.ShowDialog(this) == Eto.Forms.DialogResult.Ok)
                {
                    try
                    {
                        ImageExport.Save(_currentImage, dialog.FileName, _saveScale);
                    }
                    catch (Exception ex)
                    {
                        Rhino.UI.Dialogs.ShowMessage("Could not save the image: " + ex.Message, "External Viewer");
                    }
                }
            }

            private int _saveScale = 1;

            public void UpdateImage(Eto.Drawing.Bitmap newImage)
            {
                if (_currentImage != null)
                {
                    _currentImage.Dispose();
                }
                _currentImage = newImage;
                if (_drawable != null)
                {
                    _drawable.Invalidate();
                }
            }

            /// <summary>True once the window has been closed (by the user or by the component).</summary>
            public bool IsClosed { get; private set; }

            protected override void OnClosed(EventArgs e)
            {
                IsClosed = true;
                if (_currentImage != null)
                {
                    _currentImage.Dispose();
                    _currentImage = null;
                }
                base.OnClosed(e);
            }
        }
    }
}