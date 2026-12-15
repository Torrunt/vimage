using System;
using System.IO;
using System.Threading;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Common;
using vimage.Display;
using vimage.Utils;

namespace vimage.Modules
{
    /// <summary>Loads images (from a file or the clipboard) and sets up the view/window for them.</summary>
    internal sealed class ImageLoader(ImageViewer viewer) : Module(viewer)
    {
        /// <summary>Bitmap of image loaded via Clipboard (used to copy it back into clipboard).</summary>
        public System.Drawing.Bitmap? ClipboardBitmap;

        private bool LoadedClipboardImage = false;

        private ImageTransform Transform => Viewer.Transform;
        private WindowManager WindowManager => Viewer.WindowManager;

        public override void Setup()
        {
            AddArgument("-clearMemory", () => Graphics.ClearMemory(Viewer.Image, Viewer.File));
        }

        private bool LoadImage(string fileName)
        {
            Viewer.File = fileName;

            // Check if file still exists
            if (!File.Exists(fileName))
            {
                Graphics.RemoveFileFromMemory(fileName);
                Viewer.Folder.FolderContents.Remove(fileName);
                return false;
            }

            var loaded = Graphics.LoadImage(fileName);
            Viewer.Image = loaded?.Image;

            if (Viewer.Image is null)
                return false;

            Transform.ResetSize();
            Transform.DefaultRotation = loaded!.Value.DefaultRotation;

            return true;
        }

        private bool LoadImageFromClipboard()
        {
            Viewer.File = "";
            LoadedClipboardImage = false;

            var thread = new Thread(() =>
            {
                if (!System.Windows.Forms.Clipboard.ContainsImage())
                {
                    LoadedClipboardImage = false;
                    return;
                }

                var image = System.Windows.Forms.Clipboard.GetImage();
                if (image == null)
                {
                    LoadedClipboardImage = false;
                    return;
                }

                var stream = new MemoryStream();
                try
                {
                    image.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
                }
                catch
                {
                    LoadedClipboardImage = false;
                    return;
                }

                ClipboardBitmap = new System.Drawing.Bitmap(image);
                Viewer.Image = new Sprite(new Texture(stream));

                if (Viewer.Image == null)
                {
                    LoadedClipboardImage = false;
                    return;
                }

                Transform.ResetSize();
                Transform.DefaultRotation = 0;

                LoadedClipboardImage = true;
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join(); // wait for thread to finish

            return LoadedClipboardImage;
        }

        public bool ChangeImage(string fileName)
        {
            var transform = Transform;
            var appearance = Viewer.Appearance;

            WindowManager.Dragging = false;
            var prevSize = Viewer.Image == null ? new Vector2u() : transform.Size;
            float prevRotation = Viewer.Image == null ? 0 : transform.Rotation;
            int prevDefaultRotation = transform.DefaultRotation;

            var bounds = ImageViewerUtils.GetCurrentBounds(
                Window.Position
                    + (
                        Viewer.Image == null
                            ? new Vector2i()
                            : new Vector2i(
                                (int)(transform.Size.X * transform.CurrentZoom) / 2,
                                (int)(transform.Size.Y * transform.CurrentZoom) / 2
                            )
                    )
            );

            // Dispose of previous image
            Viewer.Image?.Dispose();
            Viewer.Image = null;

            // Load new image
            if (fileName != "" && !LoadImage(fileName))
                return false;
            else if (fileName == "" && !LoadImageFromClipboard())
                return false;

            transform.ResetView();

            // Rotation
            transform.RotateImage(
                prevRotation == prevDefaultRotation ? transform.DefaultRotation : (int)prevRotation,
                false,
                false
            );
            // Smoothing
            if (Viewer.Image is AnimatedImage animatedImage)
            {
                animatedImage.Data.Smooth =
                    Math.Min(transform.Size.X, transform.Size.Y) >= Config.SmoothingMinImageSize
                    && Config.SmoothingDefault;
                animatedImage.Data.Mipmap = Config.Mipmapping;
            }
            else if (Viewer.Image is Sprite sprite)
            {
                sprite.Texture.Smooth =
                    Math.Min(transform.Size.X, transform.Size.Y) >= Config.SmoothingMinImageSize
                    && Config.SmoothingDefault;
                if (Config.Mipmapping)
                    sprite.Texture.GenerateMipmap();
            }

            // Color
            if (Viewer.Image is not null && appearance.ImageColor != Color.White)
                appearance.SetImageColor(appearance.ImageColor);

            // Don't keep current zoom value if it wasn't set by user
            if (
                transform.AutomaticallyZoomed
                || transform.FitToMonitorHeightForced
                || Config.ImageSizing == SizingOption.FullSize
            )
            {
                transform.AutomaticallyZoomed = false;
                transform.FitToMonitorHeightForced = false;
                transform.CurrentZoom = 1;
            }
            else if (transform.CurrentZoom != 1 && Config.ImageSizing != SizingOption.KeepZoom)
            {
                // Resize Image to be similar size to previous image
                var actualPrevSize = transform.IsSideways
                    ? new Vector2u(prevSize.Y, prevSize.X)
                    : prevSize;
                transform.CurrentZoom =
                    Config.ImageSizing == SizingOption.FitHeight
                    || (
                        Config.ImageSizing == SizingOption.FitAuto
                        && actualPrevSize.Y < actualPrevSize.X
                    )
                        ? actualPrevSize.Y * transform.CurrentZoom / transform.RealSize().Y
                        : actualPrevSize.X * transform.CurrentZoom / transform.RealSize().X;
            }

            bool wasFitToMonitorDimension = transform.FitToMonitorHeightForced;
            if (Config.LimitImagesToMonitor != LimitImagesToMonitorOption.None)
            {
                // Fit to monitor height/width
                var limit = ImageViewerUtils.GetLimitOption(Config.LimitImagesToMonitor, bounds);

                if (
                    limit == LimitImagesToMonitorOption.Height
                    && (transform.FitToMonitorHeight || transform.ZoomedSize().Y > bounds.Height)
                )
                {
                    transform.Zoom((float)bounds.Height / transform.RealSize().Y, true);

                    bounds = ImageViewerUtils.GetCurrentBounds(WindowCenter());
                    WindowManager.NextWindowPos = new Vector2i(
                        WindowManager.NextWindowPos.X,
                        bounds.Top
                    );

                    if (!transform.FitToMonitorHeight)
                        transform.FitToMonitorHeightForced = true;

                    wasFitToMonitorDimension = true;
                }
                else if (
                    limit == LimitImagesToMonitorOption.Width
                    && transform.ZoomedSize().X > bounds.Width
                )
                {
                    transform.Zoom((float)bounds.Width / transform.RealSize().X, true);

                    bounds = ImageViewerUtils.GetCurrentBounds(WindowCenter());
                    WindowManager.NextWindowPos = new Vector2i(
                        bounds.Left,
                        WindowManager.NextWindowPos.Y
                    );

                    transform.AutomaticallyZoomed = true;
                    wasFitToMonitorDimension = true;
                }
            }
            if (!wasFitToMonitorDimension)
            {
                if (transform.FitToMonitorHeightForced)
                {
                    transform.Zoom(1, true);
                    transform.FitToMonitorHeightForced = false;
                }
                else if (
                    Math.Min(transform.Size.X, transform.Size.Y) * transform.CurrentZoom
                    < Config.MinImageSize
                )
                {
                    // Reisze images smaller than min size to min size
                    if (Math.Min(transform.Size.X, transform.Size.Y) < Config.MinImageSize)
                    {
                        transform.AutomaticallyZoomed = true;
                        transform.Zoom(
                            Config.MinImageSize / Math.Min(transform.Size.X, transform.Size.Y),
                            true
                        );
                    }
                    else
                        transform.Zoom(1, true);
                }
                else
                    transform.Zoom(transform.CurrentZoom, true);
            }

            var boundsPos = WindowCenter();
            bounds = ImageViewerUtils.GetCurrentBounds(boundsPos, false);
            if (bounds == default)
            {
                boundsPos = Mouse.GetPosition();
                bounds = ImageViewerUtils.GetCurrentBounds(boundsPos);
            }

            // Position Window at top-left if the image is wide (ie: a Desktop Wallpaper / Screenshot)
            // Otherwise, if image is hanging off monitor just center it.
            if (
                Config.PositionLargeWideImagesInCorner
                && transform.RealSize().X > transform.RealSize().Y
                && transform.ZoomedSize().X >= bounds.Width
            )
            {
                WindowManager.NextWindowPos = new Vector2i(bounds.Left, bounds.Top);
            }
            else if (
                !prevSize.Equals(transform.Size)
                && (
                    WindowManager.NextWindowPos.Y <= bounds.Top
                    || WindowManager.NextWindowPos.X + transform.ZoomedSize().X
                        >= bounds.Left + bounds.Width
                    || WindowManager.NextWindowPos.Y + transform.ZoomedSize().Y
                        >= bounds.Top + bounds.Height
                )
            )
            {
                WindowManager.NextWindowPos = ImageViewerUtils.GetCenterPosition(
                    transform.ZoomedSize(),
                    bounds
                );
            }

            // Temporarily set always on top to bring it infront of the taskbar?
            WindowManager.ForceAlwaysOnTopCheck(
                bounds,
                ImageViewerUtils.GetCurrentWorkingArea(boundsPos)
            );

            Window.SetTitle(fileName == "" ? "vimage" : Path.GetFileName(fileName) + " - vimage");
            Viewer.ContextMenu?.Setup();

            if (
                WindowManager.NextWindowSize.X == bounds.Width
                && WindowManager.NextWindowSize.Y == bounds.Height
            )
                DWM.PreventExlusiveFullscreen(Window); // prevent exlusive fullscreen when image is the same size as current screen

            Viewer.Crop.ViewStateHistory.Clear();

            return true;

            // Center of where the window will be
            Vector2i WindowCenter()
            {
                var size = transform.ZoomedSize();
                return WindowManager.NextWindowPos + new Vector2i((int)size.X / 2, (int)size.Y / 2);
            }
        }
    }
}
