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

            bool isWindowOpen = _viewerWindow != null && !_viewerWindow.IsDisposed;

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
                    if (_viewerWindow == null || _viewerWindow.IsDisposed)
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
        /// Provides an Icon for the component.
        /// </summary>
        protected override System.Drawing.Bitmap Icon
        {
            get
            {
                //You can add image files to your project resources and access them like this:
                // return Resources.IconForThisComponent;
                return null;
            }
        }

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

                Menu = new Eto.Forms.MenuBar
                {
                    Items =
                    {
                        new Eto.Forms.ButtonMenuItem { Text = "&File", Items = { saveCommand } }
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
                    string ext = System.IO.Path.GetExtension(dialog.FileName).ToLower();
                    Eto.Drawing.ImageFormat format = Eto.Drawing.ImageFormat.Png;
                    if (ext == ".jpg" || ext == ".jpeg") format = Eto.Drawing.ImageFormat.Jpeg;
                    else if (ext == ".bmp") format = Eto.Drawing.ImageFormat.Bitmap;
                    
                    _currentImage.Save(dialog.FileName, format);
                }
            }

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

            protected override void OnClosed(EventArgs e)
            {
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