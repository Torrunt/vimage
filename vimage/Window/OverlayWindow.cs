using System;
using SFML.Graphics;
using SFML.System;
using vimage.Core;
using vimage.Display;

namespace vimage.Window
{
    /// <summary>
    /// A transparent window that draws the image instead of the main window.
    /// Used for fullscreen mode or during zooming and window animations (if UseOverlay is enabled).
    /// This helps prevent jittering caused by the main window moving/resizing every zoom step.
    /// </summary>
    internal sealed class OverlayWindow(RenderWindow owner, Action<RenderWindow> created)
        : IDisposable
    {
        private readonly RenderWindow Owner = owner;
        private IntPtr Handle;
        private RenderWindow? Window;

        private readonly View ScreenView = new();
        private readonly View ImageView = new();
        private readonly RectangleShape BackgroundRect = new();

        /// <summary>If true; the image is being drawn on the overlay instead of the main window.</summary>
        public bool Active { get; private set; }
        private bool Revealed = false;

        /// <summary>Colour behind the image when in fullscreen mode (null when not in fullscreen).</summary>
        private Color? FullscreenBackground;
        public bool IsFullscreen => FullscreenBackground != null;

        private float BackgroundFade = 1;
        private float BackgroundFadeTarget = 1;

        /// <summary>How visible the fullscreen background is (0-1), eased in and out.</summary>
        private float BackgroundOpacity =>
            BackgroundFade * BackgroundFade * (3 - (2 * BackgroundFade));

        /// <summary>The most milliseconds a single tick can move the fade along (so it doesn't jump after a slow frame, ie: when opening vimage in fullscreen).</summary>
        private const float MaxFadeStep = 33;

        /// <summary>
        /// A window just below the overlay that blurs what's behind the fullscreen background.
        /// By changing the opacity of this window, the blur can be faded in/out along with the background colour.
        /// </summary>
        private IntPtr BlurHandle;
        private bool BlurEnabled = false;
        private float BlurOpacity = 0;
        private bool Topmost = false;

        /// <summary>The whole overlay (relative to itself).</summary>
        private IntRect FullRect => new((0, 0), Bounds.Size);

        /// <summary>Where the overlay is on the screen.</summary>
        public IntRect Bounds { get; private set; }
        private IntRect Region;
        private IntRect LastDrawnRect;

        /// <summary>Where the image will end up on the screen (once any animation has finished).</summary>
        public Vector2i ImagePos { get; private set; }
        public Vector2u ImageSize { get; private set; }

        /// <summary>Where the image is currently drawn on the screen (eases towards ImagePos/ImageSize when animating).</summary>
        private Vector2f DrawnPos;
        private Vector2f DrawnSize;
        private float DrawnRotation;

        /// <summary>Whether the overlay is currently drawing the image smaller than its actual size (ie: while animating).</summary>
        public bool IsDownscaling(Vector2u actualSize) =>
            Active
            && (
                DrawnRotation != 0
                    ? DrawnSize.X + DrawnSize.Y + 1 < actualSize.X + actualSize.Y
                    : DrawnSize.X < actualSize.X || DrawnSize.Y < actualSize.Y
            );

        /// <summary>Transition to draw the image with while it's playing.</summary>
        public SlideTransition? Transition { get; set; }

        public bool Animating =>
            DrawnPos != (Vector2f)ImagePos
            || DrawnSize != (Vector2f)ImageSize
            || DrawnRotation != 0
            || BackgroundFade != BackgroundFadeTarget;

        /// <summary>The image's drawn area relative to the overlay.</summary>
        private IntRect ImageRect
        {
            get
            {
                var left = (int)MathF.Round(DrawnPos.X);
                var top = (int)MathF.Round(DrawnPos.Y);
                var right = (int)MathF.Round(DrawnPos.X + DrawnSize.X);
                var bottom = (int)MathF.Round(DrawnPos.Y + DrawnSize.Y);
                return new IntRect(
                    (left - Bounds.Position.X, top - Bounds.Position.Y),
                    (right - left, bottom - top)
                );
            }
        }

        /// <summary>Creates the overlay window.</summary>
        public void Create()
        {
            if (Window != null)
                return;

            bool ownerHadFocus = Owner.HasFocus();
            Handle = Win32Window.CreateOverlayWindow(Owner.NativeHandle);
            Window = new RenderWindow(Handle);
            Win32Window.PreventExlusiveFullscreen(Window);
            if (ownerHadFocus)
                Owner.RequestFocus();
            created(Window);
        }

        /// <summary>
        /// Starts drawing the image on the overlay.
        /// The overlay covers the monitors the image is on.
        /// </summary>
        public void Begin(
            Vector2i imagePos,
            Vector2u imageSize,
            bool alwaysOnTop,
            bool clickThroughAble
        )
        {
            Create();

            var bounds = MonitorUtils.GetBoundsOverlapping(
                new IntRect(imagePos, (Vector2i)imageSize)
            );
            if (bounds != Bounds)
                SetBounds(bounds);
            Win32Window.SetTreatedAsFullscreen(Handle, false);
            SetTopmost(alwaysOnTop);
            Win32Window.SetClickThroughAble(Handle, clickThroughAble);

            SetImageRect(imagePos, imageSize, false);
            LastDrawnRect = ImageRect;
            Revealed = false;
            Active = true;
        }

        /// <summary>Starts drawing the image on the overlay in fullscreen mode with a customisable background colour.</summary>
        public void BeginFullscreen(
            IntRect monitor,
            Vector2i imagePos,
            Vector2u imageSize,
            Color background,
            bool blur,
            bool clickThroughAble
        )
        {
            Create();

            if (monitor != Bounds)
                SetBounds(monitor);
            Win32Window.SetTreatedAsFullscreen(Handle, true);
            SetTopmost(true);
            Win32Window.SetClickThroughAble(Handle, clickThroughAble);
            SetFullscreenStyle(background, blur);
            FadeBackground(1, 1);

            SetImageRect(imagePos, imageSize, false);
            LastDrawnRect = ImageRect;
            Revealed = false;
            Active = true;
        }

        /// <summary>Fades the fullscreen background in/out (opacity value from 0 to 1).</summary>
        public void FadeBackground(float target, float? from = null)
        {
            BackgroundFadeTarget = target;
            if (from != null)
                BackgroundFade = from.Value;
        }

        /// <summary>Changes the background colour/blur used in fullscreen mode.</summary>
        public void SetFullscreenStyle(Color background, bool blur)
        {
            FullscreenBackground = background;
            if (blur == BlurEnabled)
                return;
            BlurEnabled = blur;

            if (!blur)
            {
                HideBlur();
                return;
            }

            // Show the blur window just below the overlay)
            if (BlurHandle == IntPtr.Zero)
                BlurHandle = Win32Window.CreateBlurWindow(Owner.NativeHandle);
            SetBlurOpacity(0);
            Win32Window.SetWindowRect(BlurHandle, Bounds);
            Win32Window.SetWindowVisible(BlurHandle, true);
            SetTopmost(Topmost);
        }

        private void HideBlur()
        {
            BlurEnabled = false;
            if (BlurHandle == IntPtr.Zero)
                return;
            Win32Window.SetWindowVisible(BlurHandle, false);
            SetBlurOpacity(0);
        }

        private void SetBlurOpacity(float opacity)
        {
            if (BlurHandle == IntPtr.Zero || opacity == BlurOpacity)
                return;
            BlurOpacity = opacity;
            Win32Window.SetWindowOpacity(BlurHandle, opacity);
        }

        public void ExitFullscreen(bool alwaysOnTop)
        {
            if (!IsFullscreen)
                return;
            FullscreenBackground = null;
            HideBlur();
            SetTopmost(alwaysOnTop);

            // Cover the monitors the image is on
            var imageRect = new IntRect(ImagePos, (Vector2i)ImageSize);
            var bounds = MonitorUtils.GetBoundsOverlapping(imageRect);
            if (bounds != Bounds)
            {
                // Keep the image in the same place on the screen
                var offset = Bounds.Position - bounds.Position;
                SetBounds(bounds);
                LastDrawnRect = new IntRect(LastDrawnRect.Position + offset, LastDrawnRect.Size);
            }
            if (Revealed)
                SetRegion(ImageRect);
        }

        /// <summary>Makes the overlay show above all over windows</summary>
        public void SetTopmost(bool topmost)
        {
            Topmost = topmost;
            Win32Window.PlaceAbove(Handle, Owner.NativeHandle, topmost);

            // Directly above the main window (so below the overlay)
            if (BlurEnabled && BlurHandle != IntPtr.Zero)
                Win32Window.PlaceAbove(BlurHandle, Owner.NativeHandle, topmost);
        }

        public void SetClickThroughAble(bool clickThroughAble) =>
            Win32Window.SetClickThroughAble(Handle, clickThroughAble);

        /// <summary>Clears the overlay and makes it visible.</summary>
        public void Reveal()
        {
            Clear();
            Revealed = true;
            SetRegion(IsFullscreen ? FullRect : ImageRect);
        }

        /// <summary>Sets where the image is drawn on the screen.</summary>
        /// <param name="animate">If true; the image eases to the new position/size (see <see cref="Animate"/>) instead of jumping there.</param>
        public void SetImageRect(Vector2i pos, Vector2u size, bool animate)
        {
            ImagePos = pos;
            ImageSize = size;
            if (!animate)
            {
                DrawnPos = (Vector2f)pos;
                DrawnSize = (Vector2f)size;
                DrawnRotation = 0;
            }
        }

        /// <summary>Animates the image rotating to its new rotation.</summary>
        public void RotateFrom(float degrees) => DrawnRotation -= degrees;

        public float BackgroundFadeInDuration { get; set; } = 250f;
        public float BackgroundFadeOutDuration { get; set; } = 100f;

        /// <summary>Moves the drawn image towards its target position/size (and fades the background).</summary>
        /// <param name="duration">Milliseconds the animation takes to cover 99% of the distance (0 = instant).</param>
        /// <param name="deltaTime">Milliseconds since the last tick.</param>
        /// <returns>True if the drawn image changed (needs to be redrawn).</returns>
        public bool Animate(float duration, float deltaTime)
        {
            if (!Animating)
                return false;

            // Animate image size
            var targetPos = (Vector2f)ImagePos;
            var targetSize = (Vector2f)ImageSize;
            var by = MathUtils.LerpFactor(duration, deltaTime);
            DrawnPos = MathUtils.Lerp(DrawnPos, targetPos, by);
            DrawnSize = MathUtils.Lerp(DrawnSize, targetSize, by);
            DrawnRotation = MathUtils.Lerp(DrawnRotation, 0, by);
            if (MathF.Abs(DrawnRotation) < 0.02f)
                DrawnRotation = 0;

            // Fade the background in/out
            var fadeDuration =
                BackgroundFadeTarget > BackgroundFade
                    ? BackgroundFadeInDuration
                    : BackgroundFadeOutDuration;
            var fadeStep = fadeDuration <= 0 ? 1 : Math.Min(deltaTime, MaxFadeStep) / fadeDuration;
            BackgroundFade += Math.Clamp(
                BackgroundFadeTarget - BackgroundFade,
                -fadeStep,
                fadeStep
            );

            // Snap to the target once close enough
            if (
                IsClose(DrawnPos, targetPos)
                && IsClose(DrawnPos + DrawnSize, targetPos + targetSize)
            )
            {
                DrawnPos = targetPos;
                DrawnSize = targetSize;
            }
            return true;

            static bool IsClose(Vector2f a, Vector2f b) =>
                MathF.Abs(a.X - b.X) < 0.5f && MathF.Abs(a.Y - b.Y) < 0.5f;
        }

        /// <summary>The current fullscreen background colour with opacity.</summary>
        private Color FadedBackground
        {
            get
            {
                if (FullscreenBackground is not Color bg)
                    return Color.Transparent;
                var opacity = BackgroundOpacity;
                if (opacity >= 1)
                    return bg;

                // Scale every channel (the window's colours are premultiplied by alpha)
                return new Color(
                    (byte)(bg.R * opacity),
                    (byte)(bg.G * opacity),
                    (byte)(bg.B * opacity),
                    (byte)(bg.A * opacity)
                );
            }
        }

        /// <summary>Draws the image on the overlay using the specified view.</summary>
        /// <param name="drawExtras">Draws anything else on top of the image (using the image's view).</param>
        public void Draw(
            IDrawable? image,
            View view,
            Color background,
            Action<IRenderTarget>? drawExtras = null
        )
        {
            if (Window == null)
                return;

            var size = Window.Size;
            var rect = ImageRect;
            Window.Clear(FadedBackground);

            bool hasSize = rect.Size.X > 0 && rect.Size.Y > 0;
            if (
                Transition != null
                && (Transition.InTransition || (Transition.Active == true && IsFullscreen))
            )
            {
                DrawTransition(Transition!, rect, hasSize, image, view, background, drawExtras);
                if (Transition.InTransition)
                    rect = FullRect;
            }
            else if (hasSize)
            {
                var drawRect =
                    DrawnRotation != 0
                        ? new FloatRect(DrawnPos - (Vector2f)Bounds.Position, DrawnSize)
                        : ToFloatRect(rect);
                rect = DrawImage(Window, drawRect, image, view, background, drawExtras);
            }

            // The region takes effect immediately (unlike the drawing), so include where the image was last drawn too.
            // Prevents the previous frame from being cut off while it's still being shown.
            if (Revealed)
                SetRegion(IsFullscreen ? FullRect : Union(LastDrawnRect, rect));
            LastDrawnRect = rect;

            // Fade the blur along with the background colour
            if (IsFullscreen && BlurEnabled && Revealed)
                SetBlurOpacity(BackgroundOpacity);

            Window.Display();
        }

        private void DrawTransition(
            SlideTransition transition,
            IntRect rect,
            bool hasSize,
            IDrawable? image,
            View view,
            Color background,
            Action<IRenderTarget>? drawExtras
        ) => transition.Draw(Window!, rect, (target, drawRect) =>
            {
                if (hasSize)
                    DrawImage(target, drawRect, image, view, background, drawExtras);
            });

        /// <summary>Draws the image at a rect of the target (turned if the rotation is animating).</summary>
        /// <returns>The area drawn on.</returns>
        private IntRect DrawImage(
            IRenderTarget target,
            FloatRect rect,
            IDrawable? image,
            View view,
            Color background,
            Action<IRenderTarget>? drawExtras
        )
        {
            if (DrawnRotation != 0)
                return DrawRotatedImageAt(target, rect, image, view, background, drawExtras);
            DrawImageAt(target, rect, image, view, background, drawExtras);
            var left = (int)MathF.Floor(rect.Position.X);
            var top = (int)MathF.Floor(rect.Position.Y);
            return new IntRect(
                (left, top),
                (
                    (int)MathF.Ceiling(rect.Position.X + rect.Size.X) - left,
                    (int)MathF.Ceiling(rect.Position.Y + rect.Size.Y) - top
                )
            );
        }

        private IntRect DrawRotatedImageAt(
            IRenderTarget target,
            FloatRect rect,
            IDrawable? image,
            View view,
            Color background,
            Action<IRenderTarget>? drawExtras
        )
        {
            var size = target.Size;
            var worldSize = new Vector2f(MathF.Abs(view.Size.X), MathF.Abs(view.Size.Y));
            var scale = (rect.Size.X + rect.Size.Y) / (worldSize.X + worldSize.Y);
            var turnedSize = worldSize * scale;
            var center = rect.Position + (rect.Size / 2f);
            var turn = Angle.FromDegrees(DrawnRotation);

            if (background != Color.Transparent)
            {
                UseScreenView(target);
                BackgroundRect.Size = turnedSize;
                BackgroundRect.Origin = turnedSize / 2f;
                BackgroundRect.Position = center;
                BackgroundRect.Rotation = DrawnRotation;
                BackgroundRect.FillColor = background;
                target.Draw(BackgroundRect, new RenderStates(BlendMode.None));
            }

            if (image != null)
            {
                var flip = new Vector2f(MathF.Sign(view.Size.X), MathF.Sign(view.Size.Y));
                var rotation = view.Rotation + (flip.X * flip.Y < 0 ? turn : -turn);
                var offset = (center - ((Vector2f)size / 2f)) / scale;
                ImageView.Rotation = rotation;
                ImageView.Size = new Vector2f(size.X / scale * flip.X, size.Y / scale * flip.Y);
                ImageView.Center =
                    view.Center
                    - new Vector2f(offset.X * flip.X, offset.Y * flip.Y).RotatedBy(rotation);
                ImageView.Viewport = new FloatRect((0, 0), (1, 1));
                target.SetView(ImageView);
                target.Draw(image);
                drawExtras?.Invoke(target);
            }

            return RotatedBounds(center, turnedSize, turn);
        }

        private void DrawImageAt(
            IRenderTarget target,
            FloatRect rect,
            IDrawable? image,
            View view,
            Color background,
            Action<IRenderTarget>? drawExtras
        )
        {
            if (rect.Size.X <= 0 || rect.Size.Y <= 0)
                return;

            var size = target.Size;
            if (background != Color.Transparent)
            {
                UseScreenView(target);
                BackgroundRect.Size = rect.Size;
                BackgroundRect.Origin = new Vector2f();
                BackgroundRect.Position = rect.Position;
                BackgroundRect.Rotation = 0;
                BackgroundRect.FillColor = background;
                target.Draw(BackgroundRect, new RenderStates(BlendMode.None));
            }

            if (image != null)
            {
                // SFML rounds viewports to whole pixels, so round the rect and adjust
                // the view to place the image in the correct location.
                var viewport = new IntRect(
                    ((int)MathF.Floor(rect.Position.X), (int)MathF.Floor(rect.Position.Y)),
                    (
                        (int)MathF.Ceiling(rect.Position.X + rect.Size.X)
                            - (int)MathF.Floor(rect.Position.X),
                        (int)MathF.Ceiling(rect.Position.Y + rect.Size.Y)
                            - (int)MathF.Floor(rect.Position.Y)
                    )
                );
                var scale = new Vector2f(
                    rect.Size.X / MathF.Abs(view.Size.X),
                    rect.Size.Y / MathF.Abs(view.Size.Y)
                );
                var flip = new Vector2f(MathF.Sign(view.Size.X), MathF.Sign(view.Size.Y));
                var offset =
                    rect.Position
                    + (rect.Size / 2f)
                    - ((Vector2f)viewport.Position + ((Vector2f)viewport.Size / 2f));

                ImageView.Rotation = view.Rotation;
                ImageView.Size = new Vector2f(
                    viewport.Size.X / scale.X * flip.X,
                    viewport.Size.Y / scale.Y * flip.Y
                );
                ImageView.Center =
                    view.Center
                    - new Vector2f(
                        offset.X / scale.X * flip.X,
                        offset.Y / scale.Y * flip.Y
                    ).RotatedBy(view.Rotation);
                ImageView.Viewport = new FloatRect(
                    ((float)viewport.Position.X / size.X, (float)viewport.Position.Y / size.Y),
                    ((float)viewport.Size.X / size.X, (float)viewport.Size.Y / size.Y)
                );
                target.SetView(ImageView);
                target.Draw(image);
                drawExtras?.Invoke(target);
            }
        }

        private static FloatRect ToFloatRect(IntRect rect) =>
            new((Vector2f)rect.Position, (Vector2f)rect.Size);

        /// <summary>Draws the image as it currently looks into the transition (for the outgoing transition).</summary>
        public void CaptureForTransition(
            SlideTransition transition,
            IDrawable? image,
            View view,
            Color background
        )
        {
            if (Window == null)
                return;
            var rect = ImageRect;
            transition.CaptureOutgoing(Window.Size, rect, (target, drawRect) =>
                DrawImage(target, drawRect, image, view, background, null)
            );
        }

        private void UseScreenView(IRenderTarget target) => UseScreenView(target, target.Size);

        private void UseScreenView(IRenderTarget target, Vector2u size)
        {
            ScreenView.Center = new Vector2f(size.X / 2f, size.Y / 2f);
            ScreenView.Size = (Vector2f)size;
            target.SetView(ScreenView);
        }

        /// <summary>Area covered by a rectangle rotated around its center.</summary>
        private static IntRect RotatedBounds(Vector2f center, Vector2f size, Angle turn)
        {
            var cos = MathF.Abs(MathF.Cos(turn.Radians));
            var sin = MathF.Abs(MathF.Sin(turn.Radians));
            var halfWidth = ((size.X * cos) + (size.Y * sin)) / 2f;
            var halfHeight = ((size.X * sin) + (size.Y * cos)) / 2f;
            var left = (int)MathF.Floor(center.X - halfWidth);
            var top = (int)MathF.Floor(center.Y - halfHeight);
            var right = (int)MathF.Ceiling(center.X + halfWidth);
            var bottom = (int)MathF.Ceiling(center.Y + halfHeight);
            return new IntRect((left, top), (right - left, bottom - top));
        }

        /// <summary>Removes the image from the overlay.</summary>
        public void Clear()
        {
            Window?.Clear(Color.Transparent);
            Window?.Display();
        }

        /// <summary>Stops drawing the image on the overlay.</summary>
        public void Deactivate() => Active = false;

        /// <summary>Makes the overlay invisible and frees up its memory.</summary>
        public void Hide()
        {
            if (Window == null)
                return;

            Revealed = false;
            SetRegion(new IntRect());
            HideBlur();

            // Shrink the overlay when not in use to reduce memory usage
            SetBounds(new IntRect(Bounds.Position, (1, 1)), false);
        }

        /// <summary>Moves/resizes the overlay (without activating it).</summary>
        private void SetBounds(IntRect bounds, bool dispatchEvents = true)
        {
            Bounds = bounds;
            Win32Window.SetWindowRect(Handle, bounds);
            if (BlurEnabled && BlurHandle != IntPtr.Zero)
                Win32Window.SetWindowRect(BlurHandle, bounds);
            if (dispatchEvents)
                Window?.DispatchEvents();
        }

        /// <summary>Processes the overlay's events (called every tick).</summary>
        public void DispatchEvents() => Window?.DispatchEvents();

        public void Dispose()
        {
            Active = false;
            FullscreenBackground = null;
            BlurEnabled = false;
            if (BlurHandle != IntPtr.Zero)
            {
                Win32Window.DestroyOverlayWindow(BlurHandle);
                BlurHandle = IntPtr.Zero;
                BlurOpacity = 0;
            }
            ScreenView.Dispose();
            ImageView.Dispose();
            BackgroundRect.Dispose();
            if (Window == null)
                return;
            Window.Dispose();
            Window = null;
            Win32Window.DestroyOverlayWindow(Handle);
            Handle = IntPtr.Zero;
            Bounds = new IntRect();
            Region = new IntRect();
        }

        private void SetRegion(IntRect rect)
        {
            if (rect == Region)
                return;
            Region = rect;
            Win32Window.SetWindowRegion(Handle, rect);
        }

        private static IntRect Union(IntRect a, IntRect b)
        {
            var left = Math.Min(a.Position.X, b.Position.X);
            var top = Math.Min(a.Position.Y, b.Position.Y);
            var right = Math.Max(a.Position.X + a.Size.X, b.Position.X + b.Size.X);
            var bottom = Math.Max(a.Position.Y + a.Size.Y, b.Position.Y + b.Size.Y);
            return new IntRect((left, top), (right - left, bottom - top));
        }
    }
}
