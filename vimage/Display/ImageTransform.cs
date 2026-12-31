using System;
using System.Collections.Generic;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Common;
using vimage.Core;
using vimage.Input;
using vimage.Loading;
using vimage.Window;
using Action = vimage.Common.Action;

namespace vimage.Display
{
    /// <summary>Controls the transform of the image (size, rotation, flipping).</summary>
    internal sealed class ImageTransform(
        ViewerContext context,
        InputHandler input,
        WindowManager windowManager,
        ImageLoader loader
    ) : Module(context)
    {
        private readonly InputHandler Input = input;
        private readonly WindowManager WindowManager = windowManager;
        private readonly ImageLoader Loader = loader;

        public const float ZOOM_MIN = 0.05f;
        public const float ZOOM_MAX = 75f;

        public Vector2u Size = new();

        public View View { get; } = new();

        public int Rotation = 0;
        private int DefaultRotation = 0;
        public float CurrentZoom = 1;

        /// <summary>Whether the image is drawn smaller than its actual size (by zooming out or the overlay animating it).</summary>
        public bool IsDownscaled =>
            CurrentZoom < 1 || WindowManager.Overlay?.IsDownscaling(RealSize()) == true;

        public bool AutomaticallyZoomed = false;
        public bool FlippedX = false;
        public bool FitToMonitorHeight = false;
        public bool FitToMonitorWidth = false;
        public bool FitToMonitorHeightForced = false;

        /// <summary>If true will prevent zooming and fitting to the monitor.</summary>
        public bool DisableZooming = false;

        /// <summary>If true will zoom using the alternate anchor setting.</summary>
        private bool ZoomAlt = false;

        /// <summary>How the window is anchored when zooming (top-left, center, or cursor).</summary>
        private ZoomAnchorOption ZoomAnchor => ZoomAlt ? Config.ZoomAltAnchor : Config.ZoomAnchor;

        /// <summary>If true will resize based on working area instead of bounds (ie: screen area minus task bar).</summary>
        private bool FitToMonitorAlt = false;

        /// <summary>View center to use after the current arguments have been applied.</summary>
        private Vector2f ArgumentCenter = new();
        private bool ViewChangedByArguments = false;

        /// <summary>Amount to adjust the zoom by.</summary>
        public float ZoomStep =>
            (Input.ZoomFaster ? Config.ZoomSpeedFast : Config.ZoomSpeed) / 100f;

        /// <summary>Zoom level after one zoom in step.</summary>
        private float ZoomedIn =>
            SnapToFullSize(
                Config.ZoomRelativeToWindow ? CurrentZoom * (1 + ZoomStep) : CurrentZoom + ZoomStep
            );

        /// <summary>Zoom level after one zoom out step.</summary>
        private float ZoomedOut =>
            SnapToFullSize(
                Config.ZoomRelativeToWindow ? CurrentZoom / (1 + ZoomStep) : CurrentZoom - ZoomStep
            );

        private static float SnapToFullSize(float zoom) => Math.Abs(zoom - 1) < 0.0001f ? 1 : zoom;

        private float MinImageSizeZoom => (float)Config.MinImageSize / Math.Min(Size.X, Size.Y);

        public override void Setup()
        {
            AddModifier(Action.ZoomAlt, held => ZoomAlt = held);
            AddModifier(Action.FitToMonitorAlt, held => FitToMonitorAlt = held);

            AddAction(
                Action.ZoomIn,
                () => Zoom(Math.Min(ZoomedIn, ZOOM_MAX), ZoomAnchor, true),
                whileHeld: true
            );
            AddAction(
                Action.ZoomOut,
                () => Zoom(Math.Max(ZoomedOut, ZOOM_MIN), ZoomAnchor, true),
                whileHeld: true
            );
            AddAction(Action.RotateClockwise, () => RotateImage(Rotation + 90, animate: true));
            AddAction(Action.RotateAntiClockwise, () => RotateImage(Rotation - 90, animate: true));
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
            AddAction(Action.FitToMonitorAuto, () =>
                ToggleFitToMonitor(LimitImagesToMonitorOption.Auto)
            );

            AddArgument<uint>("-sizeX", x => SetViewFromArgument(() => Size.X = x));
            AddArgument<uint>("-sizeY", y => SetViewFromArgument(() => Size.Y = y));
            AddArgument<float>("-centerX", x => SetViewFromArgument(() => ArgumentCenter.X = x));
            AddArgument<float>("-centerY", y => SetViewFromArgument(() => ArgumentCenter.Y = y));
            AddArgument<float>("-zoom", ZoomFromArgument);
            AddArgument<int>("-rotation", RotateFromArgument);
            AddArgument("-fitToMonitorHeight", () =>
                ToggleFitToMonitor(LimitImagesToMonitorOption.Height)
            );
            AddArgument("-fitToMonitorWidth", () =>
                ToggleFitToMonitor(LimitImagesToMonitorOption.Width)
            );
            AddArgument("-fitToMonitorAuto", () =>
                ToggleFitToMonitor(LimitImagesToMonitorOption.Auto)
            );
            AddToggleArgument("-flip", FlipImage);

            Context.Arguments.Applied += OnArgumentsApplied;
            WindowManager.TitleBarShown += () => Zoom(CurrentZoom, ZoomAnchorOption.Center);
        }

        public override void OnChangeImage()
        {
            // State from the previous image
            var prevSize = Size;
            bool wasDefaultRotation = Rotation == DefaultRotation;
            var bounds = MonitorUtils.GetCurrentBounds(
                Window.Position
                    + new Vector2i((int)(Size.X * CurrentZoom) / 2, (int)(Size.Y * CurrentZoom) / 2)
            );

            ResetSize();
            DefaultRotation = Loader.DefaultRotation;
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
                var limit = GetLimitOption(Config.LimitImagesToMonitor, bounds);

                if (
                    limit == LimitImagesToMonitorOption.Height
                    && (FitToMonitorHeight || ZoomedSize().Y > bounds.Height)
                )
                {
                    Zoom((float)bounds.Height / RealSize().Y, ZoomAnchorOption.Center);

                    bounds = MonitorUtils.GetCurrentBounds(WindowCenter());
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
                    Zoom((float)bounds.Width / RealSize().X, ZoomAnchorOption.Center);

                    bounds = MonitorUtils.GetCurrentBounds(WindowCenter());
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
                    Zoom(1, ZoomAnchorOption.Center);
                    FitToMonitorHeightForced = false;
                }
                else if (Math.Min(Size.X, Size.Y) * CurrentZoom < Config.MinImageSize)
                {
                    // Reisze images smaller than min size to min size
                    if (Math.Min(Size.X, Size.Y) < Config.MinImageSize)
                    {
                        AutomaticallyZoomed = true;
                        Zoom(MinImageSizeZoom, ZoomAnchorOption.Center);
                    }
                    else
                        Zoom(1, ZoomAnchorOption.Center);
                }
                else
                    Zoom(CurrentZoom, ZoomAnchorOption.Center);
            }

            WindowManager.PositionForImage(ZoomedSize(), prevSize != Size);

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
            var bounds = MonitorUtils.GetCurrentBounds(mousePos);
            var imageSize = RealSize();
            if (Config.LimitImagesToMonitor != LimitImagesToMonitorOption.None)
            {
                // Fit to monitor height/width
                var limit = GetLimitOption(Config.LimitImagesToMonitor, bounds);

                if (limit == LimitImagesToMonitorOption.Height && imageSize.Y > bounds.Height)
                {
                    Zoom((float)bounds.Height / imageSize.Y, ZoomAnchorOption.Center);
                    FitToMonitorHeightForced = true;
                }
                else if (limit == LimitImagesToMonitorOption.Width && imageSize.X > bounds.Width)
                {
                    Zoom((float)bounds.Width / imageSize.X, ZoomAnchorOption.Center);
                    AutomaticallyZoomed = true;
                }
            }
            if (Math.Min(Size.X, Size.Y) < Config.MinImageSize)
            {
                // Reisze images smaller than min size to min size
                AutomaticallyZoomed = true;
                Zoom(MinImageSizeZoom, ZoomAnchorOption.Center);
            }

            // Center image or place in top-left corner if it's a large/wide image.
            var workingArea = MonitorUtils.GetCurrentWorkingArea(mousePos);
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
            var center = View.Center;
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

        public void SetView(View view)
        {
            View.Center = view.Center;
            View.Size = view.Size;
            View.Rotation = view.Rotation;
            View.Viewport = view.Viewport;
            View.Scissor = view.Scissor;
            Window.SetView(View);
        }

        /// <summary>Sets the view to show the whole image (unrotated and unflipped).</summary>
        private void ResetView()
        {
            View.Center = new Vector2f(Size.X / 2f, Size.Y / 2f);
            View.Size = new Vector2f(Size.X, Size.Y);
            View.Rotation = Angle.Zero;
            View.Viewport = new FloatRect((0, 0), (1, 1));
            View.Scissor = new FloatRect((0, 0), (1, 1));
            Window.SetView(View);
        }

        /// <summary>Centers the view on the given point (in image coordinates) and resizes the window to fit the current state.</summary>
        public void ApplyView(Vector2f center)
        {
            var view = View;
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
                ArgumentCenter = View.Center;
            }
            set();
            Context.Updated = true;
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
                Zoom(value, ZoomAnchorOption.Center);
        }

        private void RotateFromArgument(int rotation)
        {
            if (Rotation != rotation)
                RotateImage(rotation);
        }

        /// <summary>Window position that keeps the anchor point of the image in the same place when resized to the new size.</summary>
        private Vector2i PositionKeepingAnchor(Vector2u newSize, ZoomAnchorOption anchor)
        {
            var position = WindowManager.ImagePosition;
            if (anchor == ZoomAnchorOption.TopLeft)
                return position;

            var size = WindowManager.ImageSize;
            var point =
                anchor == ZoomAnchorOption.Cursor ? CursorAnchorPoint() : new Vector2f(0.5f, 0.5f);

            return new Vector2i(
                position.X + (int)MathF.Round(point.X * ((float)size.X - newSize.X)),
                position.Y + (int)MathF.Round(point.Y * ((float)size.Y - newSize.Y))
            );
        }

        /// <summary>Position of the image on the screen (excluding the title bar).</summary>
        private Vector2i ImageScreenPosition =>
            WindowManager.ShowTitleBar ? WindowManager.ClientPosition : WindowManager.ImagePosition;

        /// <summary>Point of the image under the cursor from 0 to 1 (snapped to the image's edges if the cursor is outside it).</summary>
        private Vector2f CursorAnchorPoint()
        {
            var imagePos = ImageScreenPosition;
            var size = WindowManager.ImageSize;
            var mousePos = Mouse.GetPosition();
            return new Vector2f(
                Math.Clamp((float)(mousePos.X - imagePos.X) / size.X, 0, 1),
                Math.Clamp((float)(mousePos.Y - imagePos.Y) / size.Y, 0, 1)
            );
        }

        /// <summary>Keeps the point of the image under the cursor in place, in the directions where the new size is larger than the bounds.</summary>
        private Vector2i KeepCursorPointIfOversized(
            Vector2i position,
            Vector2u newSize,
            IntRect bounds
        )
        {
            var imagePos = ImageScreenPosition;
            var size = WindowManager.ImageSize;
            var point = CursorAnchorPoint();

            if (newSize.X > bounds.Width)
            {
                position.X = Math.Clamp(
                    imagePos.X + (int)MathF.Round(point.X * ((float)size.X - newSize.X)),
                    bounds.Left + bounds.Width - (int)newSize.X,
                    bounds.Left
                );
            }
            if (newSize.Y > bounds.Height)
            {
                position.Y = Math.Clamp(
                    imagePos.Y + (int)MathF.Round(point.Y * ((float)size.Y - newSize.Y)),
                    bounds.Top + bounds.Height - (int)newSize.Y,
                    bounds.Top
                );
            }
            return position;
        }

        /// <param name="anchor">The point of the image that stays in place.</param>
        /// <param name="manualZoom">If true; zooming was done via input (rather than to fit the image to the monitor, etc).</param>
        public void Zoom(
            float value,
            ZoomAnchorOption anchor = ZoomAnchorOption.TopLeft,
            bool manualZoom = false
        )
        {
            if (DisableZooming)
                return;

            // Limit zooming to prevent the going past the GPU's max texture size
            if (
                value > CurrentZoom
                && (uint)Math.Ceiling(Math.Max(Size.X, Size.Y) * value) >= Texture.MaximumSize
            )
                value = CurrentZoom;

            var dragLimitToBoundsMod = WindowManager.DragLimitToBoundsMod;
            var currentBounds = new IntRect();
            if (dragLimitToBoundsMod)
            {
                currentBounds = MonitorUtils.GetCurrentBounds(Mouse.GetPosition());
                if (
                    value >= CurrentZoom
                    && (
                        WindowManager.ImageSize.X >= currentBounds.Width
                        || WindowManager.ImageSize.Y >= currentBounds.Height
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
            WindowManager.NextWindowPos = PositionKeepingAnchor(
                WindowManager.NextWindowSize,
                anchor
            );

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
                        CurrentZoom != originalZoom
                            ? PositionKeepingAnchor(WindowManager.NextWindowSize, anchor)
                            : WindowManager.ImagePosition;
                }

                WindowManager.NextWindowPos = MonitorUtils.LimitToBounds(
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

            // If window will be moved when zooming (or zoom is animated), use the overlay if enabled
            WindowManager.SmoothZoomPending =
                Config.UseOverlay
                && (anchor != ZoomAnchorOption.TopLeft || Config.ZoomAnimation)
                && manualZoom
                && !WindowManager.ShowTitleBar;

            Context.Updated = true;
        }

        public void RotateImage(
            int rotation,
            bool aroundCenter = true,
            bool updateWindowSize = true,
            bool animate = false
        )
        {
            if (rotation >= 360)
                rotation = 0;
            else if (rotation < 0)
                rotation = 270;
            var turn = (((rotation - Rotation) % 360) + 540) % 360 - 180;
            Rotation = rotation;

            var center = new Vector2f(
                Window.Position.X + (Window.Size.X / 2),
                Window.Position.Y + (Window.Size.Y / 2)
            );

            WindowManager.UnforceAlwaysOnTop();

            var view = View;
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
                Zoom(CurrentZoom, ZoomAnchorOption.Center); // make sure image is not too thin if title bar is on

            // Animation
            if (
                animate
                && turn != 0
                && Config.UseOverlay
                && Config.RotateAnimation
                && !WindowManager.ShowTitleBar
            )
            {
                WindowManager.SmoothZoomPending = true;
                WindowManager.PendingRotation = turn;
            }

            Context.Updated = true;
        }

        public bool FlipImage(int val = -1)
        {
            FlippedX = val == -1 ? !FlippedX : val == 1;
            var view = View;
            view.Size = new Vector2f(
                IsSideways ? view.Size.X : Math.Abs(view.Size.X) * (FlippedX ? -1 : 1),
                IsSideways ? Math.Abs(view.Size.Y) * (FlippedX ? -1 : 1) : view.Size.Y
            );
            Window.SetView(view);
            Context.Redraw();

            return FlippedX;
        }

        public void ToggleFitToMonitor(LimitImagesToMonitorOption dimension)
        {
            if (DisableZooming)
                return;

            WindowManager.UnforceAlwaysOnTop();

            var fitToMonitorAlt = FitToMonitorAlt;
            IntRect bounds;
            var workingArea = MonitorUtils.GetCurrentWorkingArea(Mouse.GetPosition());
            bounds = fitToMonitorAlt
                ? workingArea
                : MonitorUtils.GetCurrentBounds(Mouse.GetPosition());

            dimension = GetLimitOption(dimension, bounds);

            bool center = false;
            bool returnToFullSize = false;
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
                    Zoom(
                        (float)bounds.Height / imageSize.Y,
                        imageSize.X < bounds.Width
                            ? ZoomAnchorOption.Center
                            : ZoomAnchorOption.TopLeft
                    );
                    WindowManager.NextWindowPos =
                        WindowManager.NextWindowSize.X >= WindowManager.NextWindowSize.Y
                        && bounds.Width > bounds.Height
                            ? MonitorUtils.LimitToBounds(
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
                    Zoom((float)bounds.Width / imageSize.X, ZoomAnchorOption.Center);
                    WindowManager.NextWindowPos =
                        WindowManager.NextWindowSize.Y >= WindowManager.NextWindowSize.X
                        && bounds.Height > bounds.Width
                            ? MonitorUtils.LimitToBounds(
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
                returnToFullSize = true;
                Zoom(1, ZoomAnchorOption.Center);
                if (FitToMonitorWidth && bounds.Width > bounds.Height)
                    center = true; // center image if returning to normal size after FitToMonitorWidth (landscape monitor only)
                else
                    WindowManager.NextWindowPos = MonitorUtils.LimitToBounds(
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

            // Show the part of the image the cursor was on if it's too large to fit on the monitor
            if (returnToFullSize)
                WindowManager.NextWindowPos = KeepCursorPointIfOversized(
                    WindowManager.NextWindowPos,
                    WindowManager.NextWindowSize,
                    bounds
                );

            WindowManager.OffsetForTitleBar();

            // Temporarily set always on top to bring it infront of the taskbar?
            if (!fitToMonitorAlt)
                WindowManager.ForceAlwaysOnTopCheck(bounds, workingArea);

            // Animate the resize on the overlay if enabled
            WindowManager.SmoothZoomPending =
                Config.UseOverlay
                && Config.ZoomAnimation
                && Config.FitToMonitorAnimation
                && !WindowManager.ShowTitleBar;

            AutomaticallyZoomed = false;
        }

        /// <summary>Resets the size, view, zoom, flip and rotation (undoing any crops).</summary>
        public void ResetTransform()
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
            if (Context.Image is AnimatedImage animatedImage)
                Size = animatedImage.Texture.Size;
            else if (Context.Image is DisplayObject displayObject)
                Size = displayObject.Texture.Size;
            else if (Context.Image is Sprite sprite)
                Size = sprite.Texture.Size;
        }

        /// <summary>Gets the limit option based on the monitor orientation.</summary>
        private static LimitImagesToMonitorOption GetLimitOption(
            LimitImagesToMonitorOption option,
            IntRect bounds
        )
        {
            if (option != LimitImagesToMonitorOption.Auto)
                return option;
            return bounds.Height < bounds.Width
                ? LimitImagesToMonitorOption.Height
                : LimitImagesToMonitorOption.Width;
        }
    }
}
