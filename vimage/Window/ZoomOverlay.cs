using System;
using SFML.Graphics;
using SFML.System;
using vimage.Core;

namespace vimage.Window
{
    /// <summary>
    /// A transparent window that draws the image while it's being zoomed around its center (when SmoothZoom is on).
    /// This helps prevent jittering caused by the main window moving/resizing every zoom step.
    /// </summary>
    internal sealed class ZoomOverlay(RenderWindow owner, Action<RenderWindow> created)
        : IDisposable
    {
        private readonly RenderWindow Owner = owner;
        private IntPtr Handle;
        private RenderWindow? Window;

        /// <summary>If true; the image is being drawn on the overlay instead of the main window.</summary>
        public bool Active { get; private set; }
        private bool Revealed = false;

        private IntRect Bounds;
        private IntRect Region;
        private IntRect LastDrawnRect;

        /// <summary>Where the image will end up on the screen (once any animation has finished).</summary>
        public Vector2i ImagePos { get; private set; }
        public Vector2u ImageSize { get; private set; }

        /// <summary>Where the image is currently drawn on the screen (eases towards ImagePos/ImageSize when animating).</summary>
        private Vector2f DrawnPos;
        private Vector2f DrawnSize;

        public bool Animating => DrawnPos != (Vector2f)ImagePos || DrawnSize != (Vector2f)ImageSize;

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
            Win32Window.PlaceAbove(Handle, Owner.NativeHandle, alwaysOnTop);
            Win32Window.SetClickThroughAble(Handle, clickThroughAble);

            SetImageRect(imagePos, imageSize, false);
            LastDrawnRect = ImageRect;
            Revealed = false;
            Active = true;
        }

        /// <summary>Clears the overlay and makes it visible.</summary>
        public void Reveal()
        {
            Clear();
            Revealed = true;
            SetRegion(ImageRect);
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
            }
        }

        /// <summary>Sets where the image is currently drawn (used for animation).</summary>
        public void SetDrawnRect(Vector2f pos, Vector2f size)
        {
            DrawnPos = pos;
            DrawnSize = size;
            LastDrawnRect = ImageRect;
        }

        /// <summary>Moves the drawn image towards its target position/size.</summary>
        /// <param name="speed">Fraction of the remaining distance to cover per 60fps frame (0-1).</param>
        /// <param name="deltaTime">Milliseconds since the last tick.</param>
        /// <returns>True if the drawn image changed (needs to be redrawn).</returns>
        public bool Animate(float speed, float deltaTime)
        {
            if (!Animating)
                return false;

            var targetPos = (Vector2f)ImagePos;
            var targetSize = (Vector2f)ImageSize;
            var by = MathUtils.LerpFactor(speed, deltaTime);
            DrawnPos = MathUtils.Lerp(DrawnPos, targetPos, by);
            DrawnSize = MathUtils.Lerp(DrawnSize, targetSize, by);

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

        /// <summary>Draws the image on the overlay using the specified view.</summary>
        public void Draw(IDrawable? image, View view, Color background)
        {
            if (Window == null)
                return;

            var size = Window.Size;
            var rect = ImageRect;
            Window.Clear(Color.Transparent);

            if (rect.Size.X <= 0 || rect.Size.Y <= 0)
            {
                // Nothing to draw yet (ie: the start of the open animation)
                image = null;
            }
            else if (background != Color.Transparent)
            {
                Window.SetView(new View(new FloatRect((0, 0), (size.X, size.Y))));
                Window.Draw(
                    new RectangleShape((Vector2f)rect.Size)
                    {
                        Position = (Vector2f)rect.Position,
                        FillColor = background,
                    },
                    new RenderStates(BlendMode.None)
                );
            }

            if (image != null)
            {
                Window.SetView(
                    new View(view)
                    {
                        Viewport = new FloatRect(
                            ((float)rect.Position.X / size.X, (float)rect.Position.Y / size.Y),
                            ((float)rect.Size.X / size.X, (float)rect.Size.Y / size.Y)
                        ),
                    }
                );
                Window.Draw(image);
            }

            // The region takes effect immediately (unlike the drawing), so include where the image was last drawn too.
            // Prevents the previous frame from being cut off while it's still being shown.
            if (Revealed)
                SetRegion(Union(LastDrawnRect, rect));
            LastDrawnRect = rect;

            Window.Display();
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

            // Shrink the overlay when not in use to reduce memory usage
            SetBounds(new IntRect(Bounds.Position, (1, 1)), false);
        }

        /// <summary>Moves/resizes the overlay (without activating it).</summary>
        private void SetBounds(IntRect bounds, bool dispatchEvents = true)
        {
            Bounds = bounds;
            Win32Window.SetWindowRect(Handle, bounds);
            if (dispatchEvents)
                Window?.DispatchEvents();
        }

        /// <summary>Processes the overlay's events (called every tick).</summary>
        public void DispatchEvents() => Window?.DispatchEvents();

        public void Dispose()
        {
            Active = false;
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
