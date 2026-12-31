using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Core;
using vimage.Display;
using vimage.Input;
using Action = vimage.Common.Action;

namespace vimage.Window
{
    /// <summary>Window management: position, size, always on top, click-through, etc.</summary>
    internal sealed class WindowManager(ViewerContext context, InputHandler input) : Module(context)
    {
        private readonly InputHandler Input = input;

        /// <summary>
        /// Instead of setting the Window Position directly when the image is going to be Updated, this is set.
        /// This prevents the old image being shown at the new image location for a split-second before the new image is loaded.
        /// </summary>
        public Vector2i NextWindowPos = new();
        public Vector2u NextWindowSize = new();

        public bool ShowTitleBar = false;

        /// <summary>Called after the title bar has been enabled.</summary>
        public event System.Action? TitleBarShown;

        public bool AlwaysOnTop = false;
        private bool AlwaysOnTopForced = false;

        /// <summary>
        /// If true will turn AlwaysOnTop mode on next update if the window height >= monitor height and window width is less than monitor width.
        /// If the window is wider and taller than the monitor it will automatically be above the task bar anyway.
        /// </summary>
        private bool ForceAlwaysOnTopNextTick = false;
        public bool ClickThroughAble = false;
        public bool TaskbarIconVisible = true;

        public bool Dragging = false;
        private Vector2i DragPos = new();

        /// <summary>If true will prevent the window going outside of the monitor bounds when dragging or zooming.</summary>
        public bool DragLimitToBoundsMod = false;

        /// <summary>
        /// Draws the image instead of the main window in fullscreen mode or during zooming and window animations (if UseOverlay is enabled).
        /// This prevents the main window from having to move/resize every step which can cause jittering.
        /// </summary>
        public OverlayWindow? Overlay { get; private set; }

        /// <summary>If true; the next update is a zoom that moves the window (and will use the zoom overlay if enabled).</summary>
        public bool SmoothZoomPending = false;

        /// <summary>Degrees the image was just rotated clockwise (for animated rotation).</summary>
        public float PendingRotation = 0;

        /// <summary>How long after the last zoom step until the image is moved back to the main window.</summary>
        private const long SmoothZoomIdleTimeout = 300;
        private long LastSmoothZoomTicks = 0;

        /// <summary>
        /// If true; the image is always drawn on the overlay, which covers the monitor with a background colour.
        /// The main window still moves/resizes as normal (so everything else works the same) but is kept invisible and click-through.
        /// </summary>
        public bool Fullscreen { get; private set; }

        private bool OpenInFullscreen = false;

        /// <summary>Whether the window has been opened (arguments are applied before it opens).</summary>
        public bool Opened { get; private set; } = false;

        /// <summary>Whether it's in fullscreen (or will be once the window opens).</summary>
        public bool FullscreenOrOpeningInFullscreen => Opened ? Fullscreen : OpenInFullscreen;

        private bool OpenAnimating = false;
        private bool RotateAnimating = false;
        private bool ExitingFullscreen = false;

        private Color FullscreenBackgroundColour =>
            ColourUtils.ParseHexColour(Config.FullscreenBackgroundColour);

        /// <summary>Where the image is on the screen (the window position unless it's being shown on the overlay).</summary>
        public Vector2i ImagePosition =>
            Overlay?.Active == true ? Overlay.ImagePos : Window.Position;

        /// <summary>Size of the image on the screen (the window size unless it's being shown on the overlay).</summary>
        public Vector2u ImageSize => Overlay?.Active == true ? Overlay.ImageSize : Window.Size;

        /// <summary>Actions that can happen while smooth zooming (any other action ends it first).</summary>
        private static readonly HashSet<Action> SmoothZoomActions =
        [
            Action.ZoomIn,
            Action.ZoomOut,
            Action.ZoomFaster,
            Action.ZoomAlt,
            Action.FitToMonitorAlt,
            Action.DragLimitToMonitorBounds,
            Action.NextImage,
            Action.PrevImage,
            Action.RandomImage,
        ];

        public override void Setup()
        {
            ShowTitleBar = Config.ShowTitleBar;
            OpenInFullscreen = Config.Fullscreen;
            if (ShowTitleBar)
                Win32Window.TitleBarSetVisible(Window, true);

            AddModifier(Action.Drag, start: DragStart, end: () => Dragging = false);
            AddModifier(Action.DragLimitToMonitorBounds, held => DragLimitToBoundsMod = held);

            AddAction(Action.MoveLeft, () => MoveInDirection(-1, 0), whileHeld: true);
            AddAction(Action.MoveRight, () => MoveInDirection(1, 0), whileHeld: true);
            AddAction(Action.MoveUp, () => MoveInDirection(0, -1), whileHeld: true);
            AddAction(Action.MoveDown, () => MoveInDirection(0, 1), whileHeld: true);
            AddAction(
                Action.ToggleLock,
                () => ToggleLock(),
                whenLocked: true,
                isChecked: () => Input.Locked
            );
            AddAction(
                Action.ToggleAlwaysOnTop,
                () => ToggleAlwaysOnTop(),
                isChecked: () => AlwaysOnTop
            );
            AddAction(
                Action.ToggleClickThroughAble,
                () => ToggleClickThroughAble(),
                isChecked: () => ClickThroughAble
            );
            AddAction(Action.ToggleTitleBar, () => ToggleTitleBar(), isChecked: () => ShowTitleBar);
            AddAction(
                Action.ToggleFullscreen,
                () => ToggleFullscreen(),
                isChecked: () => Fullscreen
            );

            AddArgument<int>("-x", x => SetNextPosition(x, NextWindowPos.Y));
            AddArgument<int>("-y", y => SetNextPosition(NextWindowPos.X, y));
            AddToggleArgument("-lock", ToggleLock);
            AddToggleArgument("-alwaysOnTop", ToggleAlwaysOnTop);
            AddToggleArgument("-clickThrough", ToggleClickThroughAble);
            AddToggleArgument("-titleBar", ToggleTitleBar);
            AddToggleArgument("-taskbarIcon", ToggleTaskBarIconVisible);
            AddToggleArgument("-fullscreen", ToggleFullscreen);

            Window.MouseMoved += OnMouseMoved;
            Window.LostFocus += OnLostFocus;
            Window.GainedFocus += OnGainedFocus;
            Context.Actions.Starting += OnActionStarting;
            UpdateOverlay();
        }

        public override void OnConfigReloaded()
        {
            if (ShowTitleBar != Config.ShowTitleBar)
                _ = ToggleTitleBar();
            UpdateOverlay();

            if (Fullscreen)
            {
                Overlay?.SetFullscreenStyle(
                    FullscreenBackgroundColour,
                    Config.FullscreenBackgroundBlur
                );
                Context.Redraw();
            }
        }

        /// <summary>Creates the overlay window if it's needed (UseOverlay is on or in fullscreen), otherwise removes it.</summary>
        private void UpdateOverlay()
        {
            if (Config.UseOverlay || Fullscreen)
            {
                Overlay ??= new OverlayWindow(Window, Input.AttachWindow);
                Overlay.Create();
                Overlay.BackgroundFadeInDuration = Config.FullscreenBackgroundFadeInDuration;
                Overlay.BackgroundFadeOutDuration = Config.FullscreenBackgroundFadeOutDuration;
            }
            else if (Overlay != null)
            {
                EndSmoothZoom();
                Overlay.Dispose();
                Overlay = null;
            }
        }

        public override void OnChangeImage()
        {
            Dragging = false;

            var file = Context.File;
            Window.SetTitle(file == "" ? "vimage" : Path.GetFileName(file) + " - vimage");
        }

        public override void OnResetImage() => _ = ToggleClickThroughAble(0);

        public override IEnumerable<string> GetStateArguments()
        {
            if (AlwaysOnTop)
                yield return "-alwaysOnTop";
            yield return $"-x {Window.Position.X}";
            yield return $"-y {Window.Position.Y}";
        }

        public override bool NeedsTick =>
            Dragging
            || ForceAlwaysOnTopNextTick
            || (Overlay?.Active == true && (Overlay.Animating || !Fullscreen));

        private int AnimationDuration =>
            OpenAnimating ? Config.OpenAnimationDuration
            : RotateAnimating ? Config.RotateAnimationDuration
            : Config.ZoomAnimationDuration;

        public override bool Update(float deltaTime)
        {
            bool redraw = false;
            if (Overlay?.Active == true)
            {
                redraw = Overlay.Animate(AnimationDuration, deltaTime);
                if (!Overlay.Animating)
                    RotateAnimating = false;

                if (
                    !Fullscreen
                    && !Overlay.Animating
                    && !InImageTransition
                    && !SmoothZoomPending
                    && Environment.TickCount64 - LastSmoothZoomTicks > SmoothZoomIdleTimeout
                )
                {
                    EndSmoothZoom();
                    redraw = false;
                }
            }

            if (!Dragging)
                return redraw;
            UpdateDrag();
            return true;
        }

        public override void LateUpdate()
        {
            if (ForceAlwaysOnTopNextTick)
                ForceAlwaysOnTop();
        }

        private void OnMouseMoved(object? sender, MouseMoveEventArgs e)
        {
            if (Dragging)
                UnforceAlwaysOnTop();
        }

        private void DragStart()
        {
            if (!Dragging)
                DragPos = Input.MousePos;
            Dragging = true;
        }

        /// <summary>Where to position the window when first opening an image.</summary>
        /// <param name="imageSize">Size of the image on screen.</param>
        /// <param name="fitToMonitorHeight">Whether the image was resized to fit the height of the monitor.</param>
        public Vector2i GetInitialPosition(
            Vector2i mousePos,
            Vector2f imageSize,
            bool fitToMonitorHeight
        )
        {
            var config = Config;

            // Position window at mouse position?
            var winPos = mousePos;
            var bounds = MonitorUtils.GetCurrentBounds(winPos);
            if (
                config.PositionLargeWideImagesInCorner
                && imageSize.X > imageSize.Y
                && imageSize.X >= bounds.Width
            )
            {
                winPos = new Vector2i(bounds.Left, bounds.Top);
            }
            else if (config.OpenAtMousePosition)
            {
                // At Mouse Position
                winPos = new Vector2i(
                    mousePos.X - (int)(NextWindowSize.X / 2),
                    mousePos.Y - (int)(NextWindowSize.Y / 2)
                );
                if (!fitToMonitorHeight)
                {
                    if (winPos.Y < bounds.Top)
                        winPos.Y = bounds.Top;
                    else if (winPos.Y + NextWindowSize.Y > bounds.Top + bounds.Height)
                        winPos.Y = bounds.Top + bounds.Height - (int)NextWindowSize.Y;
                }
                else
                    winPos.Y = bounds.Top;

                if (winPos.X < bounds.Left)
                    winPos.X = bounds.Left;
                else if (winPos.X + NextWindowSize.X > bounds.Left + bounds.Width)
                    winPos.X = bounds.Left + bounds.Width - (int)NextWindowSize.X;
            }
            else
            {
                winPos = MonitorUtils.GetCenterPosition(imageSize, bounds);
            }
            return winPos;
        }

        /// <summary>Positions the window for a new image (after it has been zoomed).</summary>
        /// <param name="imageSize">Size of the image on screen.</param>
        /// <param name="sizeChanged">Whether it's a different size to the previous image.</param>
        public void PositionForImage(Vector2f imageSize, bool sizeChanged)
        {
            // Center of where the window will be
            var boundsPos =
                NextWindowPos + new Vector2i((int)imageSize.X / 2, (int)imageSize.Y / 2);
            var bounds = MonitorUtils.GetCurrentBounds(boundsPos, false);
            if (bounds == default)
            {
                boundsPos = Mouse.GetPosition();
                bounds = MonitorUtils.GetCurrentBounds(boundsPos);
            }

            // Position Window at top-left if the image is wide (ie: a Desktop Wallpaper / Screenshot)
            // Otherwise, if image is hanging off monitor just center it.
            if (
                Config.PositionLargeWideImagesInCorner
                && imageSize.X > imageSize.Y
                && imageSize.X >= bounds.Width
            )
            {
                NextWindowPos = new Vector2i(bounds.Left, bounds.Top);
            }
            else if (
                sizeChanged
                && (
                    NextWindowPos.Y <= bounds.Top
                    || NextWindowPos.X + imageSize.X >= bounds.Left + bounds.Width
                    || NextWindowPos.Y + imageSize.Y >= bounds.Top + bounds.Height
                )
            )
            {
                NextWindowPos = MonitorUtils.GetCenterPosition(imageSize, bounds);
            }

            // Temporarily set always on top to bring it infront of the taskbar?
            ForceAlwaysOnTopCheck(bounds, MonitorUtils.GetCurrentWorkingArea(boundsPos));

            // Prevent exlusive fullscreen when image is the same size as current screen
            if (NextWindowSize.X == bounds.Width && NextWindowSize.Y == bounds.Height)
                Win32Window.PreventExlusiveFullscreen(Window);
        }

        /// <summary>Updates the window to the next size and position.</summary>
        public void ApplyNext()
        {
            var rotation = PendingRotation;
            PendingRotation = 0;

            if (Fullscreen && Overlay != null)
            {
                // Move the (invisible) window as normal and show the image at the same place on the overlay
                bool animate = SmoothZoomPending && (rotation != 0 || Config.ZoomAnimation);
                SmoothZoomPending = false;
                OpenAnimating = false;
                RotateAnimating = animate && rotation != 0;
                Win32Window.SetWindowBounds(Window, NextWindowPos, NextWindowSize);
                Window.Clear(Color.Transparent);
                Window.Display();
                Overlay.SetImageRect(NextWindowPos, NextWindowSize, animate);
                if (RotateAnimating)
                    Overlay.RotateFrom(rotation);
                return;
            }

            if (InImageTransition && !SmoothZoomPending && Overlay?.Active == true)
            {
                // Show the new image on the overlay for the transition
                MoveHiddenWindow(NextWindowPos, NextWindowSize);
                Overlay.SetImageRect(NextWindowPos, NextWindowSize, false);
                return;
            }

            if (SmoothZoomPending)
            {
                // Show the zoom on the overlay instead (moved back to the window once zooming stops)
                SmoothZoomPending = false;
                OpenAnimating = false;
                RotateAnimating = rotation != 0;
                if (Overlay?.Active != true)
                    BeginSmoothZoom(rotation);
                else if (rotation != 0)
                    Overlay!.RotateFrom(rotation);
                Overlay!.SetImageRect(
                    NextWindowPos,
                    NextWindowSize,
                    RotateAnimating || Config.ZoomAnimation
                );
                LastSmoothZoomTicks = Environment.TickCount64;
                return;
            }

            EndSmoothZoom();
            Win32Window.SetWindowBounds(Window, NextWindowPos, NextWindowSize);
        }

        /// <summary>Opens the window.</summary>
        /// <param name="animate">If true; uses the open animation (if enabled).</param>
        public void Open(bool animate)
        {
            Opened = true;
            if (OpenInFullscreen)
            {
                Win32Window.SetWindowBounds(Window, NextWindowPos, NextWindowSize);
                Window.Clear(Color.Transparent);
                Window.Display();
                EnterFullscreen(
                    openAnimation: animate && CanAnimateOpenClose,
                    // Only do the background fade on open if the open animation is also enabled
                    fadeBackground: animate
                        && Config.OpenCloseAnimation
                        && Config.FullscreenBackgroundFade
                );
            }
            else if (animate)
                ApplyNextWithOpenAnimation();
            else
                ApplyNext();
        }

        public bool ToggleFullscreen(int val = -1)
        {
            if (!Opened)
            {
                // Not open yet (ie: set from launch argument)
                OpenInFullscreen = val == -1 ? !OpenInFullscreen : val == 1;
                return OpenInFullscreen;
            }

            if (val != -1 && Fullscreen == (val == 1))
                return Fullscreen;

            if (Fullscreen)
                ExitFullscreen();
            else
                EnterFullscreen();
            return Fullscreen;
        }

        /// <summary>Moves the image onto the overlay, which covers the monitor the image is on with a background colour.</summary>
        public void EnterFullscreen(bool openAnimation = false, bool? fadeBackground = null)
        {
            if (Fullscreen)
                return;

            // Still fading out - fade back in instead
            if (ExitingFullscreen && Overlay?.Active == true)
            {
                ExitingFullscreen = false;
                Fullscreen = true;
                Overlay.FadeBackground(1);

                // Make the overlay clickable again
                Overlay.SetClickThroughAble(ClickThroughAble);
                Win32Window.SetClickThroughAble(Window.NativeHandle, true);
                return;
            }

            EndSmoothZoom();
            Fullscreen = true;
            UpdateOverlay();

            var pos = Window.Position;
            var size = Window.Size;
            var center = new Vector2i(pos.X + (int)(size.X / 2), pos.Y + (int)(size.Y / 2));
            var monitor = MonitorUtils.GetCurrentBounds(center);

            // Clicks go to the overlay instead (even off the monitor)
            Win32Window.SetClickThroughAble(Window.NativeHandle, true);

            Overlay!.BeginFullscreen(
                monitor,
                pos,
                size,
                FullscreenBackgroundColour,
                Config.FullscreenBackgroundBlur,
                ClickThroughAble
            );
            // Start open animation
            if (openAnimation)
            {
                Overlay.SetDrawnRect((Vector2f)center, new Vector2f());
                OpenAnimating = true;
            }

            // Fade the background in
            var fade = fadeBackground ?? Config.FullscreenBackgroundFade;
            Overlay.FadeBackground(1, from: fade ? 0 : 1);

            // Make the overlay visible before anything is drawn on it
            Overlay.Reveal();
            Win32Window.WaitForComposition();
            Win32Window.WaitForComposition();

            // Draw the image on the overlay and clear the window in the same frame
            Context.Redraw();
            Window.Clear(Color.Transparent);
            Window.Display();
        }

        /// <summary>Fades out the fullscreen background (if enabled), then moves the image back to the window.</summary>
        public void ExitFullscreen()
        {
            if (!Fullscreen)
                return;
            Fullscreen = false;
            Overlay?.Transition?.Stop();

            if (Overlay?.Active != true)
            {
                FinishExitingFullscreen();
                if (!Config.UseOverlay)
                    UpdateOverlay();
                return;
            }

            // No fade - move the image back to the window straight away
            if (!Config.FullscreenBackgroundFade)
            {
                FinishExitingFullscreen();
                EndSmoothZoom();
                return;
            }

            ExitingFullscreen = true;
            Overlay.FadeBackground(0);
            LastSmoothZoomTicks = 0; // move the image back as soon as the fade has finished

            // Make the window clickable again
            Overlay.SetClickThroughAble(true);
            Win32Window.SetClickThroughAble(Window.NativeHandle, ClickThroughAble);
        }

        /// <summary>Stops showing the fullscreen background (the image is moved back to the window by EndSmoothZoom).</summary>
        private void FinishExitingFullscreen()
        {
            ExitingFullscreen = false;
            Overlay?.ExitFullscreen(AlwaysOnTop);
            Overlay?.SetClickThroughAble(ClickThroughAble);
            Win32Window.SetClickThroughAble(Window.NativeHandle, ClickThroughAble);

            // Redraw the overlay without the background before moving the image back to the window
            if (Overlay?.Active == true)
                Context.Redraw();
        }

        private void OnLostFocus(object? sender, EventArgs e)
        {
            // Let other windows go above the fullscreen overlay
            if (Fullscreen)
                Overlay?.SetTopmost(false);
            else
                EndSmoothZoom();
        }

        private void OnGainedFocus(object? sender, EventArgs e)
        {
            // Cover the taskbar again
            if (Fullscreen)
                Overlay?.SetTopmost(true);
        }

        /// <summary>Animates the window opening if enabled, otherwise applies the next window state.</summary>
        public void ApplyNextWithOpenAnimation()
        {
            if (!CanAnimateOpenClose)
            {
                ApplyNext();
                return;
            }

            var start = new Vector2i(
                NextWindowPos.X + (int)(NextWindowSize.X / 2),
                NextWindowPos.Y + (int)(NextWindowSize.Y / 2)
            );

            // Keep the window invisible until the animation has finished (see EndSmoothZoom)
            SmoothZoomPending = false;
            Win32Window.SetWindowBounds(Window, start, new Vector2u());

            Overlay!.Begin(NextWindowPos, NextWindowSize, AlwaysOnTop, ClickThroughAble);
            Overlay.SetDrawnRect((Vector2f)start, new Vector2f());
            Overlay.Reveal();

            OpenAnimating = true;
            LastSmoothZoomTicks = 0;
        }

        /// <summary>Animates the window closing if enabled. Blocks until the animation has finished.</summary>
        public void AwaitCloseAnimation()
        {
            if (!CanAnimateOpenClose)
                return;

            var pos = ImagePosition;
            var size = ImageSize;
            var end = new Vector2i(pos.X + (int)(size.X / 2), pos.Y + (int)(size.Y / 2));

            if (Overlay!.Active != true)
                BeginSmoothZoom();
            SmoothZoomPending = false;
            OpenAnimating = false;
            Overlay.Transition?.Stop();
            Overlay.SetImageRect(end, new Vector2u(), true);
            if (Config.FullscreenBackgroundFade)
                Overlay.FadeBackground(0);

            // The image shrinks while closing
            if (Context.Image is AnimatedImage animatedImage)
                animatedImage.NeedsMipmaps = true;

            var duration = Config.CloseAnimationDuration;
            var clock = Stopwatch.StartNew();
            while (Overlay.Animating)
            {
                FramePacer.WaitForNextFrame(Window.NativeHandle);
                Overlay.DispatchEvents();
                Overlay.Animate(duration, (float)clock.Elapsed.TotalMilliseconds);
                clock.Restart();
                Context.Redraw();
            }
        }

        private bool CanAnimateOpenClose =>
            Config.OpenCloseAnimation && Config.UseOverlay && !ShowTitleBar && Overlay != null;

        /// <summary>Moves the image from the window to the overlay.</summary>
        private void BeginSmoothZoom(float rotation = 0)
        {
            UpdateOverlay();
            Overlay!.Begin(Window.Position, Window.Size, AlwaysOnTop, ClickThroughAble);
            if (rotation != 0)
                Overlay.RotateFrom(rotation);

            // Make the overlay visible before anything is drawn on it
            Overlay.Reveal();
            Win32Window.WaitForComposition();
            Win32Window.WaitForComposition();

            // Draw the image on the overlay and clear the window in the same frame
            // (this prevents flashing with semi-transparent images)
            Context.Redraw();
            Window.Clear(Color.Transparent);
            Window.Display();
        }

        /// <summary>Moves the image from the overlay back to the window.</summary>
        private void EndSmoothZoom()
        {
            SmoothZoomPending = false;
            OpenAnimating = false;
            RotateAnimating = false;
            if (Fullscreen)
                return;
            Overlay?.Transition?.Stop();

            // Ending early while the fullscreen background is fading out
            if (ExitingFullscreen)
                FinishExitingFullscreen();

            if (Overlay?.Active != true)
                return;

            // There is nothing drawn on the window, so it can be moved without the image jumping
            Overlay.Deactivate();
            Win32Window.SetWindowBounds(Window, Overlay.ImagePos, Overlay.ImageSize);
            Window.Clear(Color.Transparent);
            Window.Display();

            // Mouse position was relative to where the window was
            Input.MousePos = Mouse.GetPosition(Window);

            // Draw the image on the window and clear the overlay in the same frame
            Win32Window.WaitForComposition();
            Win32Window.WaitForComposition();
            Context.Redraw();
            Overlay.Clear();

            // Only hide the overlay once the window is showing the image
            Win32Window.WaitForComposition();
            Win32Window.WaitForComposition();
            Overlay.Hide();

            // Remove the overlay if it was only needed for fullscreen
            if (!Config.UseOverlay)
                UpdateOverlay();
        }

        /// <summary>Whether a transition between two images is playing.</summary>
        private bool InImageTransition => Overlay?.Transition?.InTransition == true;

        /// <summary>Whether a transition can be played when changing image.</summary>
        public bool CanPlayImageTransition =>
            Config.UseOverlay && (Fullscreen || !ShowTitleBar) && Overlay != null;

        public OverlayWindow BeginImageTransition()
        {
            if (ExitingFullscreen)
                EndSmoothZoom();

            SmoothZoomPending = false;
            OpenAnimating = false;
            RotateAnimating = false;
            if (Fullscreen)
                return Overlay!;

            if (Overlay?.Active != true)
                BeginSmoothZoom();
            else
                MoveHiddenWindow(Overlay.ImagePos, Overlay.ImageSize);

            // The transition can use the whole overlay, so let clicks go through to the window
            Overlay!.SetClickThroughAble(true);
            LastSmoothZoomTicks = 0; // move the image back as soon as the transition has finished
            return Overlay;
        }

        public void EndImageTransition()
        {
            Overlay?.Transition?.Stop();
            EndSmoothZoom();
        }

        public void OnImageTransitionFinished(SlideTransition transition)
        {
            if (Overlay is null || Overlay.Transition != transition)
                return;
            Overlay.Transition = null;
            if (!Fullscreen && !ExitingFullscreen)
                Overlay.SetClickThroughAble(ClickThroughAble);
        }

        private void MoveHiddenWindow(Vector2i pos, Vector2u size)
        {
            Win32Window.SetWindowBounds(Window, pos, size);
            Window.Clear(Color.Transparent);
            Window.Display();
        }

        private void OnActionStarting(Action? action)
        {
            if (action is Action a && SmoothZoomActions.Contains(a))
                return;
            EndSmoothZoom();
        }

        /// <summary>The top-left position of the image area (taking the title bar into account).</summary>
        public Vector2i ClientPosition =>
            ShowTitleBar ? Win32Window.GetWindowClientPos(Window.NativeHandle) : Window.Position;

        /// <summary>Offsets the next window position to account for the title bar (if enabled).</summary>
        public void OffsetForTitleBar()
        {
            if (ShowTitleBar)
                NextWindowPos -= Win32Window.GetTitleBarDifference(Window.NativeHandle);
        }

        /// <summary>Centers the window within the bounds.</summary>
        /// <param name="contentSize">Size of the image on screen (used to work out the center).</param>
        public void CenterWithin(IntRect bounds, Vector2f contentSize)
        {
            NextWindowPos = new Vector2i(
                NextWindowSize.X >= bounds.Width - 2
                    ? bounds.Left
                    : bounds.Left + (bounds.Width / 2) - ((int)contentSize.X / 2),
                NextWindowSize.Y >= bounds.Height - 2
                    ? bounds.Top
                    : bounds.Top + (bounds.Height / 2) - ((int)contentSize.Y / 2)
            );
        }

        /// <summary>Moves the window to follow the mouse while dragging (called every tick).</summary>
        private void UpdateDrag()
        {
            NextWindowPos = new Vector2i(
                Mouse.GetPosition().X - DragPos.X,
                Mouse.GetPosition().Y - DragPos.Y
            );
            if (DragLimitToBoundsMod)
            {
                // limit to monitor bounds
                var currentBounds = MonitorUtils.GetCurrentBounds(Mouse.GetPosition());
                var left = currentBounds.Left;
                var top = currentBounds.Top;
                var right = left + currentBounds.Width - (int)Window.Size.X;
                var bottom = currentBounds.Top + currentBounds.Height - (int)Window.Size.Y;

                if (Window.Size.X > currentBounds.Width)
                {
                    if (NextWindowPos.X > left)
                        NextWindowPos.X = left;
                    else if (NextWindowPos.X < right)
                        NextWindowPos.X = right;
                }
                else if (NextWindowPos.X < left)
                    NextWindowPos.X = left;
                else if (NextWindowPos.X > right)
                    NextWindowPos.X = right;

                if (Window.Size.Y > currentBounds.Height)
                {
                    if (NextWindowPos.Y > top)
                        NextWindowPos.Y = top;
                    else if (NextWindowPos.Y < bottom)
                        NextWindowPos.Y = bottom;
                }
                else if (NextWindowPos.Y < top)
                    NextWindowPos.Y = top;
                else if (NextWindowPos.Y > bottom)
                    NextWindowPos.Y = bottom;
            }
            OffsetForTitleBar();
            Window.Position = NextWindowPos;
            if (Fullscreen)
                Overlay?.SetImageRect(NextWindowPos, Window.Size, false);
        }

        private void SetNextPosition(int x, int y)
        {
            NextWindowPos = new Vector2i(x, y);
            Context.Updated = true;
        }

        /// <summary>Moves the window in the given direction immediately.</summary>
        private void MoveInDirection(int x, int y)
        {
            if (Dragging)
                return;
            var speed = Input.ZoomFaster ? Config.MoveSpeedFast : Config.MoveSpeed;
            NextWindowPos.X += x * speed;
            NextWindowPos.Y += y * speed;
            Window.Position = NextWindowPos;
            if (Fullscreen)
            {
                Overlay?.SetImageRect(NextWindowPos, Window.Size, false);
                Context.Redraw();
            }
        }

        public bool ToggleLock(int val = -1)
        {
            Input.Locked = val == -1 ? !Input.Locked : val == 1;
            Dragging = false;

            return Input.Locked;
        }

        public bool ToggleAlwaysOnTop(int val = -1)
        {
            if (val != -1 && AlwaysOnTop == (val == 1))
                return AlwaysOnTop;

            AlwaysOnTop = val == -1 ? !AlwaysOnTop : val == 1;
            AlwaysOnTopForced = false;
            Win32Window.SetAlwaysOnTop(Window.NativeHandle, AlwaysOnTop);

            return AlwaysOnTop;
        }

        private void ForceAlwaysOnTop()
        {
            ForceAlwaysOnTopNextTick = false;
            AlwaysOnTop = true;
            AlwaysOnTopForced = true;
            Win32Window.SetAlwaysOnTop(Window.NativeHandle);
        }

        /// <summary>Turns Always On Top off if it was forced.</summary>
        public void UnforceAlwaysOnTop()
        {
            ForceAlwaysOnTopNextTick = false;

            if (!AlwaysOnTopForced)
                return;

            AlwaysOnTop = false;
            AlwaysOnTopForced = false;
            Win32Window.SetAlwaysOnTop(Window.NativeHandle, false);
        }

        public void ForceAlwaysOnTopCheck(IntRect bounds, IntRect workingArea)
        {
            if (
                NextWindowSize.Y >= bounds.Height
                && NextWindowSize.X < bounds.Width
                && (
                    (
                        bounds.Height != workingArea.Height
                        && (
                            NextWindowPos.Y + NextWindowSize.Y
                                >= workingArea.Top + workingArea.Height
                            || NextWindowPos.Y <= workingArea.Top
                        )
                    )
                    || (
                        bounds.Width != workingArea.Width
                        && (
                            NextWindowPos.X <= workingArea.Left
                            || NextWindowPos.X + NextWindowSize.X
                                >= workingArea.Left + workingArea.Width
                        )
                    )
                )
            )
                ForceAlwaysOnTopNextTick = true;
        }

        public bool ToggleClickThroughAble(int val = -1)
        {
            if (val != -1 && ClickThroughAble == (val == 1))
                return ClickThroughAble;

            ClickThroughAble = val == -1 ? !ClickThroughAble : val == 1;

            // In fullscreen the overlay gets the clicks (the window is always click-through)
            if (Fullscreen)
                Overlay?.SetClickThroughAble(ClickThroughAble);
            else
                Win32Window.SetClickThroughAble(Window.NativeHandle, ClickThroughAble);

            return ClickThroughAble;
        }

        public bool ToggleTitleBar(int val = -1)
        {
            if (val != -1 && ShowTitleBar == (val == 1))
                return ShowTitleBar;

            // Can't show the title bar in fullscreen
            if (!ShowTitleBar)
                ExitFullscreen();

            var diff = ShowTitleBar
                ? Win32Window.GetTitleBarDifference(Window.NativeHandle)
                : new Vector2i();

            ShowTitleBar = val == -1 ? !ShowTitleBar : val == 1;

            Win32Window.TitleBarSetVisible(Window, ShowTitleBar);
            if (ShowTitleBar)
            {
                Window.Position -= Win32Window.GetTitleBarDifference(Window.NativeHandle);
                TitleBarShown?.Invoke();
            }
            else
            {
                NextWindowPos = Window.Position + diff;
                Context.Updated = true;
            }

            return ShowTitleBar;
        }

        public bool ToggleTaskBarIconVisible(int val = -1)
        {
            if (val != -1 && TaskbarIconVisible == (val == 1))
                return TaskbarIconVisible;

            TaskbarIconVisible = val == -1 ? !TaskbarIconVisible : val == 1;
            Win32Window.TaskBarIconSetVisible(Window.NativeHandle, TaskbarIconVisible);

            return TaskbarIconVisible;
        }
    }
}
