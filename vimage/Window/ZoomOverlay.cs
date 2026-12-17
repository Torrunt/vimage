using System;
using SFML.Graphics;
using SFML.System;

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
        public Vector2i ImagePos { get; private set; }
        public Vector2u ImageSize { get; private set; }

        /// <summary>The image's area relative to the overlay.</summary>
        private IntRect ImageRect => new(ImagePos - Bounds.Position, (Vector2i)ImageSize);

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

            ImagePos = imagePos;
            ImageSize = imageSize;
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
        public void SetImageRect(Vector2i pos, Vector2u size)
        {
            ImagePos = pos;
            ImageSize = size;
        }

        /// <summary>Draws the image on the overlay using the specified view.</summary>
        public void Draw(IDrawable? image, View view, Color background)
        {
            if (Window == null)
                return;

            var size = Window.Size;
            var rect = ImageRect;
            Window.Clear(Color.Transparent);

            if (background != Color.Transparent)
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
