using System;
using System.Collections.Generic;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Common;
using vimage.Display;
using vimage.Utils;
using Action = vimage.Common.Action;

namespace vimage.Modules
{
    /// <summary>Controls the transform of the image (size, rotation, flipping).</summary>
    internal sealed class ImageTransform(ImageViewer viewer) : Module(viewer)
    {
        public const float ZOOM_MIN = 0.05f;
        public const float ZOOM_MAX = 75f;

        public Vector2u Size = new();
        public int Rotation = 0;
        private int DefaultRotation = 0;
        public float CurrentZoom = 1;
        public bool AutomaticallyZoomed = false;
        public bool FlippedX = false;
        public bool FitToMonitorHeight = false;
        public bool FitToMonitorWidth = false;
        public bool FitToMonitorHeightForced = false;

        /// <summary>If true will prevent zooming and fitting to the monitor.</summary>
        public bool DisableZooming = false;

        /// <summary>If true will use the fast speed for zooming, moving and adjusting transparency.</summary>
        public bool ZoomFaster = false;

        /// <summary>If true will zoom from the top-left corner of the window instead of the center.</summary>
        private bool ZoomAlt = false;

        /// <summary>If true will resize based on working area instead of bounds (ie: screen area minus task bar).</summary>
        private bool FitToMonitorAlt = false;

        /// <summary>View center to use after the current arguments have been applied.</summary>
        private Vector2f ArgumentCenter = new();
        private bool ViewChangedByArguments = false;

        /// <summary>Amount to adjust the zoom by.</summary>
        public float ZoomStep => (ZoomFaster ? Config.ZoomSpeedFast : Config.ZoomSpeed) / 100f;

        private WindowManager WindowManager => Viewer.WindowManager;

        public override void Setup()
        {
            AddModifier(Action.ZoomFaster, held => ZoomFaster = held);
            AddModifier(Action.ZoomAlt, held => ZoomAlt = held);
            AddModifier(Action.FitToMonitorAlt, held => FitToMonitorAlt = held);

            AddAction(
                Action.ZoomIn,
                () => Zoom(Math.Min(CurrentZoom + ZoomStep, ZOOM_MAX), !ZoomAlt, true),
                whileHeld: true
            );
            AddAction(
                Action.ZoomOut,
                () => Zoom(Math.Max(CurrentZoom - ZoomStep, ZOOM_MIN), !ZoomAlt, true),
                whileHeld: true
            );
            AddAction(Action.RotateClockwise, () => RotateImage(Rotation + 90));
            AddAction(Action.RotateAntiClockwise, () => RotateImage(Rotation - 90));
            AddAction(Action.Flip, () => FlipImage(), isChecked: () => FlippedX);
            AddAction(
                Action.FitToMonitorHeight,
                () => ToggleFitToMonitor(LimitImagesToMonitorOption.Height),
                isChecked: () => FitToMonitorHeight
            );
            AddAction(
                Action.FitToMonitorWidth,
                () => ToggleFitToMonitor(LimitImagesToMonitorOption.Width),
                isChecked: () => FitToMonitorWidth
            );
            AddAction(
                Action.FitToMonitorAuto,
                () => ToggleFitToMonitor(LimitImagesToMonitorOption.Auto)
            );
            AddAction(Action.ResetImage, Viewer.ResetImage);
            AddAction(Action.RerenderSVG, RenderSVGAtCurrentZoom);

            AddArgument<uint>("-sizeX", x => SetViewFromArgument(() => Size.X = x));
            AddArgument<uint>("-sizeY", y => SetViewFromArgument(() => Size.Y = y));
            AddArgument<float>("-centerX", x => SetViewFromArgument(() => ArgumentCenter.X = x));
            AddArgument<float>("-centerY", y => SetViewFromArgument(() => ArgumentCenter.Y = y));
            AddArgument<float>("-zoom", ZoomFromArgument);
            AddArgument<int>("-rotation", RotateFromArgument);
            AddArgument("-reset", Viewer.ResetImage);
            AddArgument("-rerenderSVG", RenderSVGAtCurrentZoom);
            AddArgument(
                "-fitToMonitorHeight",
                () => ToggleFitToMonitor(LimitImagesToMonitorOption.Height)
            );
            AddArgument(
                "-fitToMonitorWidth",
                () => ToggleFitToMonitor(LimitImagesToMonitorOption.Width)
            );
            AddArgument(
                "-fitToMonitorAuto",
                () => ToggleFitToMonitor(LimitImagesToMonitorOption.Auto)
            );
            AddToggleArgument("-flip", FlipImage);

            Viewer.Arguments.Applied += OnArgumentsApplied;
        }

        public override void OnChangeImage()
        {
            // State from the previous image
            var prevSize = Size;
            bool wasDefaultRotation = Rotation == DefaultRotation;
            var bounds = ImageViewerUtils.GetCurrentBounds(
                Window.Position
                    + new Vector2i((int)(Size.X * CurrentZoom) / 2, (int)(Size.Y * CurrentZoom) / 2)
            );

            ResetSize();
            DefaultRotation = Viewer.Loader.DefaultRotation;
            ResetView();
            RotateImage(wasDefaultRotation ? DefaultRotation : Rotation, false, false);

            // Don't keep current zoom value if it wasn't set by user
            if (
                AutomaticallyZoomed
                || FitToMonitorHeightForced
                || Config.ImageSizing == SizingOption.FullSize
            )
            {
                AutomaticallyZoomed = false;
                FitToMonitorHeightForced = false;
                CurrentZoom = 1;
            }
            else if (CurrentZoom != 1 && Config.ImageSizing != SizingOption.KeepZoom)
            {
                // Resize Image to be similar size to previous image
                var actualPrevSize = IsSideways ? new Vector2u(prevSize.Y, prevSize.X) : prevSize;
                CurrentZoom =
                    Config.ImageSizing == SizingOption.FitHeight
                    || (
                        Config.ImageSizing == SizingOption.FitAuto
                        && actualPrevSize.Y < actualPrevSize.X
                    )
                        ? actualPrevSize.Y * CurrentZoom / RealSize().Y
                        : actualPrevSize.X * CurrentZoom / RealSize().X;
            }

            bool wasFitToMonitorDimension = FitToMonitorHeightForced;
            if (Config.LimitImagesToMonitor != LimitImagesToMonitorOption.None)
            {
                // Fit to monitor height/width
                var limit = ImageViewerUtils.GetLimitOption(Config.LimitImagesToMonitor, bounds);

                if (
                    limit == LimitImagesToMonitorOption.Height
                    && (FitToMonitorHeight || ZoomedSize().Y > bounds.Height)
                )
                {
                    Zoom((float)bounds.Height / RealSize().Y, true);

                    bounds = ImageViewerUtils.GetCurrentBounds(WindowCenter());
                    WindowManager.NextWindowPos = new Vector2i(
                        WindowManager.NextWindowPos.X,
                        bounds.Top
                    );

                    if (!FitToMonitorHeight)
                        FitToMonitorHeightForced = true;

                    wasFitToMonitorDimension = true;
                }
                else if (limit == LimitImagesToMonitorOption.Width && ZoomedSize().X > bounds.Width)
                {
                    Zoom((float)bounds.Width / RealSize().X, true);

                    bounds = ImageViewerUtils.GetCurrentBounds(WindowCenter());
                    WindowManager.NextWindowPos = new Vector2i(
                        bounds.Left,
                        WindowManager.NextWindowPos.Y
                    );

                    AutomaticallyZoomed = true;
                    wasFitToMonitorDimension = true;
                }
            }
            if (!wasFitToMonitorDimension)
            {
                if (FitToMonitorHeightForced)
                {
                    Zoom(1, true);
                    FitToMonitorHeightForced = false;
                }
                else if (Math.Min(Size.X, Size.Y) * CurrentZoom < Config.MinImageSize)
                {
                    // Reisze images smaller than min size to min size
                    if (Math.Min(Size.X, Size.Y) < Config.MinImageSize)
                    {
                        AutomaticallyZoomed = true;
                        Zoom(Config.MinImageSize / Math.Min(Size.X, Size.Y), true);
                    }
                    else
                        Zoom(1, true);
                }
                else
                    Zoom(CurrentZoom, true);
            }

            WindowManager.PositionForImage(prevSize != Size);

            // Center of where the window will be
            Vector2i WindowCenter()
            {
                var size = ZoomedSize();
                return WindowManager.NextWindowPos + new Vector2i((int)size.X / 2, (int)size.Y / 2);
            }
        }

        public override void OnResetImage()
        {
            ResetTransform();

            // Forcre Fit To Monitor Height?
            var mousePos = Mouse.GetPosition();
            var bounds = ImageViewerUtils.GetCurrentBounds(mousePos);
            var imageSize = RealSize();
            if (Config.LimitImagesToMonitor != LimitImagesToMonitorOption.None)
            {
                // Fit to monitor height/width
                var limit = ImageViewerUtils.GetLimitOption(Config.LimitImagesToMonitor, bounds);

                if (limit == LimitImagesToMonitorOption.Height && imageSize.Y > bounds.Height)
                {
                    Zoom((float)bounds.Height / imageSize.Y, true);
                    FitToMonitorHeightForced = true;
                }
                else if (limit == LimitImagesToMonitorOption.Width && imageSize.X > bounds.Width)
                {
                    Zoom((float)bounds.Width / imageSize.X, true);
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
            var workingArea = ImageViewerUtils.GetCurrentWorkingArea(mousePos);
            var currentWorkingArea = !FitToMonitorHeightForced ? workingArea : bounds;

            if (
                Config.PositionLargeWideImagesInCorner
                && imageSize.X > imageSize.Y
                && ZoomedSize().X >= bounds.Width
            )
                WindowManager.NextWindowPos = new Vector2i(bounds.Left, bounds.Top);
            else
                WindowManager.CenterWithin(currentWorkingArea, ZoomedSize());

            // Temporarily set always on top to bring it infront of the taskbar?
            WindowManager.ForceAlwaysOnTopCheck(bounds, workingArea);
        }

        public override IEnumerable<string> GetStateArguments()
        {
            var center = Window.GetView().Center;
            yield return $"-sizeX {Size.X}";
            yield return $"-sizeY {Size.Y}";
            yield return $"-centerX {center.X}";
            yield return $"-centerY {center.Y}";
            if (CurrentZoom != 1)
                yield return $"-zoom {CurrentZoom}";
            if (FlippedX)
                yield return "-flip";
            if (Rotation != 0)
                yield return $"-rotation {Rotation}";
        }

        /// <summary>True if the image is rotated 90 or 270 degrees (so its width and height are swapped).</summary>
        public bool IsSideways => Rotation == 90 || Rotation == 270;

        /// <summary>The real size of the image (unzoomed)</summary>
        public Vector2u RealSize() => IsSideways ? new Vector2u(Size.Y, Size.X) : Size;

        /// <summary>Size of the image as it appears on screen at the current zoom.</summary>
        public Vector2f ZoomedSize()
        {
            var size = RealSize();
            return new Vector2f(size.X * CurrentZoom, size.Y * CurrentZoom);
        }

        /// <summary>Window size needed to show the image at the current zoom.</summary>
        public Vector2u ZoomedWindowSize(bool roundUp = false)
        {
            var size = ZoomedSize();
            return roundUp
                ? new Vector2u((uint)Math.Ceiling(size.X), (uint)Math.Ceiling(size.Y))
                : new Vector2u((uint)size.X, (uint)size.Y);
        }

        /// <summary>View size for the current size, rotation and flip.</summary>
        public Vector2f ViewSize()
        {
            return IsSideways
                ? new Vector2f(Size.Y, Size.X * (FlippedX ? -1 : 1))
                : new Vector2f(Size.X * (FlippedX ? -1 : 1), Size.Y);
        }

        /// <summary>Sets the view to show the whole image (unrotated and unflipped).</summary>
        private void ResetView()
        {
            Window.SetView(
                new View(Window.DefaultView)
                {
                    Center = new Vector2f(Size.X / 2f, Size.Y / 2f),
                    Size = new Vector2f(Size.X, Size.Y),
                }
            );
        }

        /// <summary>Centers the view on the given point (in image coordinates) and resizes the window to fit the current state.</summary>
        public void ApplyView(Vector2f center)
        {
            var view = Window.GetView();
            view.Center = center;
            view.Size = ViewSize();
            Window.SetView(view);
            WindowManager.NextWindowSize = ZoomedWindowSize();
            Window.Size = WindowManager.NextWindowSize;
        }

        /// <summary>Changes the size/center of the view (the view is updated after all arguments have been applied).</summary>
        private void SetViewFromArgument(System.Action set)
        {
            if (!ViewChangedByArguments)
            {
                ViewChangedByArguments = true;
                ArgumentCenter = Window.GetView().Center;
            }
            set();
            Viewer.Updated = true;
        }

        private void OnArgumentsApplied()
        {
            if (!ViewChangedByArguments)
                return;
            ViewChangedByArguments = false;
            ApplyView(ArgumentCenter);
        }

        private void ZoomFromArgument(float value)
        {
            if (value != 0)
                Zoom(value, true);
        }

        private void RotateFromArgument(int rotation)
        {
            if (Rotation != rotation)
                RotateImage(rotation);
        }

        /// <summary>Window position that keeps the window centered on the same point when resized to the new size.</summary>
        private Vector2i PositionKeepingCenter(Vector2u newSize)
        {
            var difference =
                new Vector2i((int)newSize.X, (int)newSize.Y)
                - new Vector2i((int)Window.Size.X, (int)Window.Size.Y);
            return new Vector2i(
                Window.Position.X - (difference.X / 2),
                Window.Position.Y - (difference.Y / 2)
            );
        }

        public void Zoom(float value, bool center = false, bool manualZoom = false)
        {
            if (DisableZooming)
                return;

            // Limit zooming to prevent the going past the GPU's max texture size
            if (value > CurrentZoom && (uint)Math.Ceiling(Size.X * value) >= Texture.MaximumSize)
                value = CurrentZoom;

            var dragLimitToBoundsMod = WindowManager.DragLimitToBoundsMod;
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

            WindowManager.Dragging = false;
            WindowManager.UnforceAlwaysOnTop();

            if (WindowManager.ShowTitleBar && CurrentZoom <= originalZoom && ZoomedSize().X < 130)
                CurrentZoom = Math.Max(130f / RealSize().X, CurrentZoom); // limit zoom if title bar is on

            WindowManager.NextWindowSize = ZoomedWindowSize(true);
            WindowManager.NextWindowPos = center
                ? PositionKeepingCenter(WindowManager.NextWindowSize)
                : Window.Position;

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
                    CurrentZoom = (float)WindowManager.NextWindowSize.X / RealSize().X;

                    WindowManager.NextWindowPos =
                        center && CurrentZoom != originalZoom
                            ? PositionKeepingCenter(WindowManager.NextWindowSize)
                            : Window.Position;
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

            Viewer.Updated = true;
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

            WindowManager.UnforceAlwaysOnTop();

            var view = Window.GetView();
            view.Rotation = Angle.FromDegrees(-Rotation);
            view.Size = ViewSize();
            Window.SetView(view);

            var windowSize = ZoomedWindowSize();
            if (updateWindowSize)
                WindowManager.NextWindowSize = windowSize;
            WindowManager.NextWindowPos = aroundCenter
                ? new Vector2i(
                    (int)center.X - (int)(windowSize.X / 2),
                    (int)center.Y - (int)(windowSize.Y / 2)
                )
                : Window.Position;

            if (WindowManager.ShowTitleBar && updateWindowSize)
                Zoom(CurrentZoom, true); // make sure image is not too thin if title bar is on

            Viewer.Updated = true;
        }

        public bool FlipImage(int val = -1)
        {
            FlippedX = val == -1 ? !FlippedX : val == 1;
            var view = Window.GetView();
            view.Size = new Vector2f(
                IsSideways ? view.Size.X : Math.Abs(view.Size.X) * (FlippedX ? -1 : 1),
                IsSideways ? Math.Abs(view.Size.Y) * (FlippedX ? -1 : 1) : view.Size.Y
            );
            Window.SetView(view);
            Viewer.Redraw();

            return FlippedX;
        }

        public void ToggleFitToMonitor(LimitImagesToMonitorOption dimension)
        {
            if (DisableZooming)
                return;

            WindowManager.UnforceAlwaysOnTop();

            var fitToMonitorAlt = FitToMonitorAlt;
            IntRect bounds;
            var workingArea = ImageViewerUtils.GetCurrentWorkingArea(Mouse.GetPosition());
            bounds = fitToMonitorAlt
                ? workingArea
                : ImageViewerUtils.GetCurrentBounds(Mouse.GetPosition());

            dimension = ImageViewerUtils.GetLimitOption(dimension, bounds);

            bool center = false;
            if (
                CurrentZoom == 1
                || (FitToMonitorHeight && dimension != LimitImagesToMonitorOption.Height)
                || (FitToMonitorWidth && dimension != LimitImagesToMonitorOption.Width)
            )
            {
                // Fit to Monitor Height/Width
                var imageSize = RealSize();
                if (dimension == LimitImagesToMonitorOption.Height)
                {
                    FitToMonitorWidth = false;
                    FitToMonitorHeight = true;
                    Zoom((float)bounds.Height / imageSize.Y, imageSize.X < bounds.Width);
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
                    Zoom((float)bounds.Width / imageSize.X, true);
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
            else if (center || RealSize().X >= bounds.Width) // Position Window at center if originally large
                WindowManager.CenterWithin(bounds, ZoomedSize());

            if (WindowManager.ShowTitleBar)
                WindowManager.NextWindowPos -= DWM.GetTitleBarDifference(Window.NativeHandle);

            // Temporarily set always on top to bring it infront of the taskbar?
            if (!fitToMonitorAlt)
                WindowManager.ForceAlwaysOnTopCheck(bounds, workingArea);

            AutomaticallyZoomed = false;
        }

        /// <summary>Resets the size, view, zoom, flip and rotation (undoing any crops).</summary>
        private void ResetTransform()
        {
            ResetSize();
            ResetView();
            Zoom(1f);
            AutomaticallyZoomed = false;
            FlippedX = false;
            RotateImage(DefaultRotation);
        }

        private void ResetSize()
        {
            if (Viewer.Image is AnimatedImage animatedImage)
                Size = animatedImage.Texture.Size;
            else if (Viewer.Image is DisplayObject displayObject)
                Size = displayObject.Texture.Size;
            else if (Viewer.Image is Sprite sprite)
                Size = sprite.Texture.Size;
        }

        public void RenderSVGAtCurrentZoom()
        {
            if (
                CurrentZoom == 1
                || Viewer.Image is null
                || !Viewer.File.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
            )
                return;

            var targetWidth = (uint)(Size.X * CurrentZoom);
            var targetHeight = (uint)(Size.Y * CurrentZoom);

            var densityX = targetWidth / (Size.X / 72.0);
            var densityY = targetHeight / (Size.Y / 72.0);

            var texture = Graphics.GetTexture(
                Viewer.File,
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

            Viewer.Image = new Sprite(tex.Texture);
            ResetTransform();
            Viewer.Appearance.ApplyToImage();
        }
    }
}
