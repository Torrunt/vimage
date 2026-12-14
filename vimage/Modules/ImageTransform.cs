using System;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Common;
using vimage.Display;
using vimage.Utils;

namespace vimage.Modules
{
    /// <summary>Controls the transform of the image (size, rotation, flipping).</summary>
    internal sealed class ImageTransform(ImageViewer viewer)
    {
        public const float ZOOM_MIN = 0.05f;
        public const float ZOOM_MAX = 75f;

        public Vector2u Size = new();
        public int Rotation = 0;
        public int DefaultRotation = 0;
        public float CurrentZoom = 1;
        public bool AutomaticallyZoomed = false;
        public bool FlippedX = false;
        public bool FitToMonitorHeight = false;
        public bool FitToMonitorWidth = false;
        public bool FitToMonitorHeightForced = false;

        private Config Config => viewer.Config;
        private RenderWindow Window => viewer.Window;
        private WindowManager WindowManager => viewer.WindowManager;

        public void Zoom(float value, bool center = false, bool manualZoom = false)
        {
            // Prevent zooming while cropping
            if (viewer.Crop.Cropping)
                return;

            // Limit zooming to prevent the going past the GPU's max texture size
            if (value > CurrentZoom && (uint)Math.Ceiling(Size.X * value) >= Texture.MaximumSize)
                value = CurrentZoom;

            var dragLimitToBoundsMod = viewer.Input.DragLimitToBoundsMod;
            var currentBounds = new IntRect();
            if (dragLimitToBoundsMod)
            {
                currentBounds = ImageViewerUtils.GetCurrentBounds(Mouse.GetPosition());
                if (
                    value >= CurrentZoom
                    && (
                        Window.Size.X >= currentBounds.Width
                        || Window.Size.Y >= currentBounds.Height
                    )
                )
                    return;
            }

            float originalZoom = CurrentZoom;
            CurrentZoom = value;

            viewer.Input.Dragging = false;
            WindowManager.UnforceAlwaysOnTop();

            if (
                WindowManager.ShowTitleBar
                && CurrentZoom <= originalZoom
                && CurrentImageSize().X * CurrentZoom < 130
            )
                CurrentZoom = Math.Max(130f / CurrentImageSize().X, CurrentZoom); // limit zoom if title bar is on

            if (center)
            {
                var newSize =
                    Rotation == 0 || Rotation == 180
                        ? new Vector2u(
                            (uint)Math.Ceiling(Size.X * CurrentZoom),
                            (uint)Math.Ceiling(Size.Y * CurrentZoom)
                        )
                        : new Vector2u(
                            (uint)Math.Ceiling(Size.Y * CurrentZoom),
                            (uint)Math.Ceiling(Size.X * CurrentZoom)
                        );
                var difference =
                    new Vector2i((int)newSize.X, (int)newSize.Y)
                    - new Vector2i((int)Window.Size.X, (int)Window.Size.Y);
                WindowManager.NextWindowSize = newSize;
                WindowManager.NextWindowPos = new Vector2i(
                    Window.Position.X - (difference.X / 2),
                    Window.Position.Y - (difference.Y / 2)
                );
            }
            else
            {
                WindowManager.NextWindowSize =
                    Rotation == 0 || Rotation == 180
                        ? new Vector2u(
                            (uint)Math.Ceiling(Size.X * CurrentZoom),
                            (uint)Math.Ceiling(Size.Y * CurrentZoom)
                        )
                        : new Vector2u(
                            (uint)Math.Ceiling(Size.Y * CurrentZoom),
                            (uint)Math.Ceiling(Size.X * CurrentZoom)
                        );
                WindowManager.NextWindowPos = Window.Position;
            }

            if (dragLimitToBoundsMod)
            {
                // limit to monitor bounds
                if (
                    WindowManager.NextWindowSize.X > currentBounds.Width
                    || WindowManager.NextWindowSize.Y > currentBounds.Height
                )
                {
                    // recalculate zoom size
                    float monitorRatio = (float)currentBounds.Width / currentBounds.Height;
                    float windowRatio =
                        (float)WindowManager.NextWindowSize.X / WindowManager.NextWindowSize.Y;

                    if (windowRatio <= monitorRatio)
                    {
                        // limit to monitor height
                        float r = (float)currentBounds.Height / WindowManager.NextWindowSize.Y;
                        WindowManager.NextWindowSize = new Vector2u(
                            (uint)(WindowManager.NextWindowSize.X * r),
                            (uint)currentBounds.Height
                        );
                    }
                    else
                    {
                        // limit to monitor width
                        float r = (float)currentBounds.Width / WindowManager.NextWindowSize.X;
                        WindowManager.NextWindowSize = new Vector2u(
                            (uint)currentBounds.Width,
                            (uint)(WindowManager.NextWindowSize.Y * r)
                        );
                    }
                    CurrentZoom =
                        (float)WindowManager.NextWindowSize.X
                        / ((Rotation == 0 || Rotation == 180) ? Size.X : Size.Y);

                    if (center && CurrentZoom != originalZoom)
                    {
                        var difference =
                            new Vector2i(
                                (int)WindowManager.NextWindowSize.X,
                                (int)WindowManager.NextWindowSize.Y
                            ) - new Vector2i((int)Window.Size.X, (int)Window.Size.Y);
                        WindowManager.NextWindowPos = new Vector2i(
                            Window.Position.X - (difference.X / 2),
                            Window.Position.Y - (difference.Y / 2)
                        );
                    }
                    else
                        WindowManager.NextWindowPos = Window.Position;
                }

                WindowManager.NextWindowPos = ImageViewerUtils.LimitToBounds(
                    WindowManager.NextWindowPos,
                    WindowManager.NextWindowSize,
                    currentBounds
                );
            }

            if (manualZoom)
            {
                AutomaticallyZoomed = false;
                FitToMonitorHeightForced = false;
                FitToMonitorHeight = false;
                FitToMonitorWidth = false;
            }

            viewer.Updated = true;
        }

        public void RotateImage(
            int rotation,
            bool aroundCenter = true,
            bool updateWindowSize = true
        )
        {
            if (rotation >= 360)
                rotation = 0;
            else if (rotation < 0)
                rotation = 270;
            Rotation = rotation;

            var center = new Vector2f(
                Window.Position.X + (Window.Size.X / 2),
                Window.Position.Y + (Window.Size.Y / 2)
            );
            Vector2u WindowSize;

            WindowManager.UnforceAlwaysOnTop();

            var view = Window.GetView();
            view.Rotation = Angle.FromDegrees(-Rotation);
            if (Rotation == 90 || Rotation == 270)
            {
                WindowSize = new Vector2u(
                    (uint)(Size.Y * CurrentZoom),
                    (uint)(Size.X * CurrentZoom)
                );
                view.Size = new Vector2f(Size.Y, Size.X * (FlippedX ? -1 : 1));
            }
            else
            {
                WindowSize = new Vector2u(
                    (uint)(Size.X * CurrentZoom),
                    (uint)(Size.Y * CurrentZoom)
                );
                view.Size = new Vector2f(Size.X * (FlippedX ? -1 : 1), Size.Y);
            }
            Window.SetView(view);

            if (updateWindowSize)
                WindowManager.NextWindowSize = WindowSize;
            WindowManager.NextWindowPos = aroundCenter
                ? new Vector2i(
                    (int)center.X - (int)(WindowSize.X / 2),
                    (int)center.Y - (int)(WindowSize.Y / 2)
                )
                : Window.Position;

            if (WindowManager.ShowTitleBar && updateWindowSize)
                Zoom(CurrentZoom, true); // make sure image is not too thin if title bar is on

            viewer.Updated = true;
        }

        public Vector2u CurrentImageSize()
        {
            return (Rotation == 0 || Rotation == 180) ? Size : new Vector2u(Size.Y, Size.X);
        }

        public bool FlipImage(int val = -1)
        {
            FlippedX = val == -1 ? !FlippedX : val == 1;
            var view = Window.GetView();
            view.Size = new Vector2f(
                Rotation == 90 || Rotation == 270
                    ? view.Size.X
                    : Math.Abs(view.Size.X) * (FlippedX ? -1 : 1),
                Rotation == 90 || Rotation == 270
                    ? Math.Abs(view.Size.Y) * (FlippedX ? -1 : 1)
                    : view.Size.Y
            );
            Window.SetView(view);
            viewer.Redraw();

            return FlippedX;
        }

        public void ToggleFitToMonitor(LimitImagesToMonitorOption dimension)
        {
            if (viewer.Crop.Cropping)
                return;

            WindowManager.UnforceAlwaysOnTop();

            var fitToMonitorAlt = viewer.Input.FitToMonitorAlt;
            IntRect bounds;
            var workingArea = ImageViewerUtils.GetCurrentWorkingArea(Mouse.GetPosition());
            bounds = fitToMonitorAlt
                ? workingArea
                : ImageViewerUtils.GetCurrentBounds(Mouse.GetPosition());

            if (dimension == LimitImagesToMonitorOption.Auto)
            {
                dimension =
                    bounds.Height < bounds.Width
                        ? LimitImagesToMonitorOption.Height
                        : LimitImagesToMonitorOption.Width;
            }

            bool center = false;
            if (
                CurrentZoom == 1
                || (FitToMonitorHeight && dimension != LimitImagesToMonitorOption.Height)
                || (FitToMonitorWidth && dimension != LimitImagesToMonitorOption.Width)
            )
            {
                // Fit to Monitor Height/Width
                if (dimension == LimitImagesToMonitorOption.Height)
                {
                    FitToMonitorWidth = false;
                    FitToMonitorHeight = true;
                    if (Rotation == 90 || Rotation == 270)
                        Zoom((float)bounds.Height / Size.X, Size.Y < bounds.Width);
                    else
                        Zoom((float)bounds.Height / Size.Y, Size.X < bounds.Width);
                    WindowManager.NextWindowPos =
                        WindowManager.NextWindowSize.X >= WindowManager.NextWindowSize.Y
                        && bounds.Width > bounds.Height
                            ? ImageViewerUtils.LimitToBounds(
                                WindowManager.NextWindowPos,
                                WindowManager.NextWindowSize,
                                bounds
                            )
                            : new Vector2i(WindowManager.NextWindowPos.X, bounds.Top);
                }
                else if (dimension == LimitImagesToMonitorOption.Width)
                {
                    FitToMonitorWidth = true;
                    FitToMonitorHeight = false;
                    if (Rotation == 90 || Rotation == 270)
                        Zoom((float)bounds.Width / Size.Y, true);
                    else
                        Zoom((float)bounds.Width / Size.X, true);
                    WindowManager.NextWindowPos =
                        WindowManager.NextWindowSize.Y >= WindowManager.NextWindowSize.X
                        && bounds.Height > bounds.Width
                            ? ImageViewerUtils.LimitToBounds(
                                WindowManager.NextWindowPos,
                                WindowManager.NextWindowSize,
                                bounds
                            )
                            : new Vector2i(bounds.Left, WindowManager.NextWindowPos.Y);
                }
            }
            else
            {
                // Full Size
                Zoom(1, true);
                if (FitToMonitorWidth && bounds.Width > bounds.Height)
                    center = true; // center image if returning to normal size after FitToMonitorWidth (landscape monitor only)
                else
                    WindowManager.NextWindowPos = ImageViewerUtils.LimitToBounds(
                        WindowManager.NextWindowPos,
                        WindowManager.NextWindowSize,
                        bounds
                    );

                FitToMonitorHeight = false;
                FitToMonitorWidth = false;
            }

            // Position window
            if (
                Config.PositionLargeWideImagesInCorner
                && WindowManager.NextWindowSize.X >= bounds.Width
                && bounds.Width > bounds.Height
            )
                WindowManager.NextWindowPos = new Vector2i(bounds.Left, bounds.Top); // Position Window at 0,0 if the image is large (ie: a Desktop wallpaper)
            else if (center || CurrentImageSize().X >= bounds.Width) // Position Window at center if originally large
                WindowManager.NextWindowPos = new Vector2i(
                    WindowManager.NextWindowSize.X >= bounds.Width - 2
                        ? bounds.Left
                        : bounds.Left
                            + (bounds.Width / 2)
                            - ((int)(CurrentImageSize().X * CurrentZoom) / 2),
                    WindowManager.NextWindowSize.Y >= bounds.Height - 2
                        ? bounds.Top
                        : bounds.Top
                            + (bounds.Height / 2)
                            - ((int)(CurrentImageSize().Y * CurrentZoom) / 2)
                );

            if (WindowManager.ShowTitleBar)
                WindowManager.NextWindowPos -= DWM.GetTitleBarDifference(Window.NativeHandle);

            // Temporarily set always on top to bring it infront of the taskbar?
            if (!fitToMonitorAlt)
                WindowManager.ForceAlwaysOnTopCheck(bounds, workingArea);

            AutomaticallyZoomed = false;
        }

        public void ResetImage()
        {
            // Reset size / crops
            ResetSize();

            Window.SetView(
                new View(Window.DefaultView)
                {
                    Center = new Vector2f(Size.X / 2f, Size.Y / 2f),
                    Size = new Vector2f(Size.X, Size.Y),
                }
            );

            // Zoom, Flip and Rotate
            Zoom(1f);
            AutomaticallyZoomed = false;
            FlippedX = false;
            RotateImage(DefaultRotation);

            // Color
            if (viewer.Appearance.ImageColor != Color.White)
                viewer.Appearance.SetImageColor(Color.White);

            // Click-Through-Able?
            if (WindowManager.ClickThroughAble)
                _ = WindowManager.ToggleClickThroughAble();

            // Forcre Fit To Monitor Height?
            var mousePos = Mouse.GetPosition();
            var bounds = ImageViewerUtils.GetCurrentBounds(mousePos);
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

                if (limit == LimitImagesToMonitorOption.Height && Size.Y > bounds.Height)
                {
                    Zoom((float)bounds.Height / Size.Y, true);
                    FitToMonitorHeightForced = true;
                }
                else if (limit == LimitImagesToMonitorOption.Width && Size.X > bounds.Width)
                {
                    Zoom((float)bounds.Width / Size.X, true);
                    AutomaticallyZoomed = true;
                }
            }
            if (Math.Min(Size.X, Size.Y) < Config.MinImageSize)
            {
                // Reisze images smaller than min size to min size
                AutomaticallyZoomed = true;
                Zoom(Config.MinImageSize / Math.Min(Size.X, Size.Y), true);
            }

            // Center image or place in top-left corner if it's a large/wide image.
            IntRect currentWorkingArea;
            var workingArea = ImageViewerUtils.GetCurrentWorkingArea(mousePos);
            currentWorkingArea = !FitToMonitorHeightForced ? workingArea : bounds;

            if (
                Config.PositionLargeWideImagesInCorner
                && Size.X > Size.Y
                && Size.X * CurrentZoom >= bounds.Width
            )
            {
                // Position Window at 0,0 if the image is large (ie: a Desktop wallpaper)
                WindowManager.NextWindowPos = new Vector2i(bounds.Left, bounds.Top);
            }
            else
            {
                // Center
                WindowManager.NextWindowPos = new Vector2i(
                    WindowManager.NextWindowSize.X >= currentWorkingArea.Width - 2
                        ? currentWorkingArea.Left
                        : currentWorkingArea.Left
                            + (currentWorkingArea.Width / 2)
                            - ((int)(Size.X * CurrentZoom) / 2),
                    WindowManager.NextWindowSize.Y >= currentWorkingArea.Height - 2
                        ? currentWorkingArea.Top
                        : currentWorkingArea.Top
                            + (currentWorkingArea.Height / 2)
                            - ((int)(Size.Y * CurrentZoom) / 2)
                );
            }

            // Temporarily set always on top to bring it infront of the taskbar?
            WindowManager.ForceAlwaysOnTopCheck(bounds, workingArea);

            viewer.Crop.ViewStateHistory.Clear();

            if (Config.ClearMemoryOnResetImage)
                Graphics.ClearMemory(viewer.Image, viewer.File);
        }

        public void ResetSize()
        {
            if (viewer.Image is AnimatedImage animatedImage)
                Size = animatedImage.Texture.Size;
            else if (viewer.Image is DisplayObject displayObject)
                Size = displayObject.Texture.Size;
            else if (viewer.Image is Sprite sprite)
                Size = sprite.Texture.Size;
        }

        public void RenderSVGAtCurrentZoom()
        {
            if (
                CurrentZoom == 1
                || viewer.Image is null
                || !viewer.File.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
            )
                return;

            var targetWidth = (uint)(Size.X * CurrentZoom);
            var targetHeight = (uint)(Size.Y * CurrentZoom);

            var densityX = targetWidth / (Size.X / 72.0);
            var densityY = targetHeight / (Size.Y / 72.0);

            var texture = Graphics.GetTexture(
                viewer.File,
                new ImageMagick.MagickReadSettings
                {
                    Density = new ImageMagick.Density(densityX, densityY),
                    Width = targetWidth,
                    Height = targetHeight,
                    BackgroundColor = ImageMagick.MagickColors.None,
                },
                false
            );
            if (texture == null || texture is not SingleTexture tex)
                return;

            viewer.Image = new Sprite(tex.Texture);
            ResetSize();

            Window.SetView(
                new View(Window.DefaultView)
                {
                    Center = new Vector2f(Size.X / 2f, Size.Y / 2f),
                    Size = new Vector2f(Size.X, Size.Y),
                }
            );
            // Zoom, Flip and Rotate
            Zoom(1f);
            AutomaticallyZoomed = false;
            FlippedX = false;
            RotateImage(DefaultRotation);
        }
    }
}
