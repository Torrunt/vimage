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
    internal sealed class ImageLoader(ImageViewer viewer)
    {
        /// <summary>Bitmap of image loaded via Clipboard (used to copy it back into clipboard).</summary>
        public System.Drawing.Bitmap? ClipboardBitmap;

        private bool LoadedClipboardImage = false;

        private Config Config => viewer.Config;
        private RenderWindow Window => viewer.Window;
        private ImageTransform Transform => viewer.Transform;
        private WindowManager WindowManager => viewer.WindowManager;

        private bool LoadImage(string fileName)
        {
            viewer.File = fileName;

            // Check if file still exists
            if (!File.Exists(fileName))
            {
                Graphics.RemoveFileFromMemory(fileName);
                viewer.Folder.FolderContents.Remove(fileName);
                return false;
            }

            var loaded = Graphics.LoadImage(fileName);
            viewer.Image = loaded?.Image;

            if (viewer.Image is null)
                return false;

            Transform.ResetSize();
            Transform.DefaultRotation = loaded!.Value.DefaultRotation;

            return true;
        }

        private bool LoadImageFromClipboard()
        {
            viewer.File = "";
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
                viewer.Image = new Sprite(new Texture(stream));

                if (viewer.Image == null)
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
            var appearance = viewer.Appearance;

            viewer.Input.Dragging = false;
            var prevSize = viewer.Image == null ? new Vector2u() : transform.Size;
            float prevRotation = viewer.Image == null ? 0 : transform.Rotation;
            int prevDefaultRotation = transform.DefaultRotation;

            var bounds = ImageViewerUtils.GetCurrentBounds(
                Window.Position
                    + (
                        viewer.Image == null
                            ? new Vector2i()
                            : new Vector2i(
                                (int)(transform.Size.X * transform.CurrentZoom) / 2,
                                (int)(transform.Size.Y * transform.CurrentZoom) / 2
                            )
                    )
            );

            // Dispose of previous image
            viewer.Image?.Dispose();
            viewer.Image = null;

            // Load new image
            if (fileName != "" && !LoadImage(fileName))
                return false;
            else if (fileName == "" && !LoadImageFromClipboard())
                return false;

            var view = Window.DefaultView;
            view.Center = new Vector2f(transform.Size.X / 2f, transform.Size.Y / 2f);
            view.Size = new Vector2f(transform.Size.X, transform.Size.Y);
            Window.SetView(view);

            // Rotation
            transform.RotateImage(
                prevRotation == prevDefaultRotation ? transform.DefaultRotation : (int)prevRotation,
                false,
                false
            );
            // Smoothing
            if (viewer.Image is AnimatedImage animatedImage)
            {
                animatedImage.Data.Smooth =
                    Math.Min(transform.Size.X, transform.Size.Y) >= Config.SmoothingMinImageSize
                    && Config.SmoothingDefault;
                animatedImage.Data.Mipmap = Config.Mipmapping;
            }
            else if (viewer.Image is Sprite sprite)
            {
                sprite.Texture.Smooth =
                    Math.Min(transform.Size.X, transform.Size.Y) >= Config.SmoothingMinImageSize
                    && Config.SmoothingDefault;
                if (Config.Mipmapping)
                    sprite.Texture.GenerateMipmap();
            }

            // Color
            if (viewer.Image is not null && appearance.ImageColor != Color.White)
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
                var actualPrevSize =
                    (transform.Rotation == 0 || transform.Rotation == 180)
                        ? prevSize
                        : new Vector2u(prevSize.Y, prevSize.X);
                transform.CurrentZoom =
                    Config.ImageSizing == SizingOption.FitHeight
                    || (
                        Config.ImageSizing == SizingOption.FitAuto
                        && actualPrevSize.Y < actualPrevSize.X
                    )
                        ? actualPrevSize.Y * transform.CurrentZoom / transform.CurrentImageSize().Y
                        : actualPrevSize.X * transform.CurrentZoom / transform.CurrentImageSize().X;
            }

            bool wasFitToMonitorDimension = transform.FitToMonitorHeightForced;
            if (Config.LimitImagesToMonitor != LimitImagesToMonitorOption.None)
            {
                // Fit to monitor height/width
                var limit = Config.LimitImagesToMonitor;

                if (limit == LimitImagesToMonitorOption.Auto)
                {
                    limit =
                        bounds.Height < bounds.Width
                            ? LimitImagesToMonitorOption.Height
                            : LimitImagesToMonitorOption.Width;
                }

                if (
                    limit == LimitImagesToMonitorOption.Height
                    && (
                        transform.FitToMonitorHeight
                        || transform.CurrentImageSize().Y * transform.CurrentZoom > bounds.Height
                    )
                )
                {
                    transform.Zoom((float)bounds.Height / transform.CurrentImageSize().Y, true);

                    bounds = ImageViewerUtils.GetCurrentBounds(
                        WindowManager.NextWindowPos
                            + new Vector2i(
                                (int)(transform.CurrentImageSize().X * transform.CurrentZoom) / 2,
                                (int)(transform.CurrentImageSize().Y * transform.CurrentZoom) / 2
                            )
                    );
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
                    && transform.CurrentImageSize().X * transform.CurrentZoom > bounds.Width
                )
                {
                    transform.Zoom((float)bounds.Width / transform.CurrentImageSize().X, true);

                    bounds = ImageViewerUtils.GetCurrentBounds(
                        WindowManager.NextWindowPos
                            + new Vector2i(
                                (int)(transform.CurrentImageSize().X * transform.CurrentZoom) / 2,
                                (int)(transform.CurrentImageSize().Y * transform.CurrentZoom) / 2
                            )
                    );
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

            var boundsPos =
                WindowManager.NextWindowPos
                + new Vector2i(
                    (int)(transform.CurrentImageSize().X * transform.CurrentZoom) / 2,
                    (int)(transform.CurrentImageSize().Y * transform.CurrentZoom) / 2
                );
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
                && transform.CurrentImageSize().X > transform.CurrentImageSize().Y
                && transform.CurrentImageSize().X * transform.CurrentZoom >= bounds.Width
            )
            {
                WindowManager.NextWindowPos = new Vector2i(bounds.Left, bounds.Top);
            }
            else if (
                !prevSize.Equals(transform.Size)
                && (
                    WindowManager.NextWindowPos.Y <= bounds.Top
                    || WindowManager.NextWindowPos.X
                        + (transform.CurrentImageSize().X * transform.CurrentZoom)
                        >= bounds.Left + bounds.Width
                    || WindowManager.NextWindowPos.Y
                        + (transform.CurrentImageSize().Y * transform.CurrentZoom)
                        >= bounds.Top + bounds.Height
                )
            )
            {
                WindowManager.NextWindowPos = new Vector2i(
                    bounds.Left
                        + (int)(
                            (
                                bounds.Width
                                - (transform.CurrentImageSize().X * transform.CurrentZoom)
                            ) / 2
                        ),
                    bounds.Top
                        + (int)(
                            (
                                bounds.Height
                                - (transform.CurrentImageSize().Y * transform.CurrentZoom)
                            ) / 2
                        )
                );
            }

            // Temporarily set always on top to bring it infront of the taskbar?
            WindowManager.ForceAlwaysOnTopCheck(
                bounds,
                ImageViewerUtils.GetCurrentWorkingArea(boundsPos)
            );

            Window.SetTitle(fileName == "" ? "vimage" : Path.GetFileName(fileName) + " - vimage");
            viewer.ContextMenu?.Setup();

            if (
                WindowManager.NextWindowSize.X == bounds.Width
                && WindowManager.NextWindowSize.Y == bounds.Height
            )
                DWM.PreventExlusiveFullscreen(Window); // prevent exlusive fullscreen when image is the same size as current screen

            viewer.Crop.ViewStateHistory.Clear();

            return true;
        }
    }
}
