using System;
using SFML.Graphics;
using SFML.System;
using vimage.Common;

namespace vimage.Display
{
    /// <summary>
    /// Plays a transition between the previous image and the current one on the overlay.
    /// Slideshows transitions can also come with a showing animation that animates the image over time.
    /// During a transition each image is drawn into its own texture (the size of the overlay) so it can be animated as a whole layer.
    /// </summary>
    internal sealed class SlideTransition : IDisposable
    {
        private static readonly BlendMode PremultipliedAlpha = new(
            BlendMode.Factor.One,
            BlendMode.Factor.OneMinusSrcAlpha
        );

        /// <summary>The longest a single frame should move the transition along (so a slow image load doesn't skip it).</summary>
        public const float MaxStep = 50;

        private RenderTexture? OutgoingTexture;
        private RenderTexture? IncomingTexture;
        private Sprite? OutgoingSprite;
        private Sprite? IncomingSprite;
        private readonly View ScreenView = new();

        /// <summary>A layer's showing animation and how far through it is.</summary>
        private sealed class ShowingAnimation(TransitionLayer layer, float duration, int iteration)
        {
            public readonly TransitionLayer Layer = layer;

            public readonly float Duration = duration;
            public readonly int Iteration = iteration;
            public float Time = 0;

            public LayerState Evaluate() => Layer.Evaluate(Time, Iteration, Duration);

            public bool Finished => Time >= Layer.GetEnd(Duration);
        }

        /// <summary>The current image's showing animation.</summary>
        private ShowingAnimation? Showing;

        /// <summary>The previous image and it's state.</summary>
        private sealed record OutgoingImage(
            IntRect Rect,
            FloatRect DrawnRect,
            LayerState Captured,
            ShowingAnimation? Showing
        )
        {
            /// <summary>How far its showing animation has moved since it was captured.</summary>
            public RemainingShowing GetRemainingShowing(Vector2u size)
            {
                var now = Showing?.Evaluate() ?? Captured;
                var offset =
                    GetPixelOffset(now.Transform, (Vector2f)Rect.Size, size)
                    - GetPixelOffset(Captured.Transform, (Vector2f)Rect.Size, size);
                var scale = new Vector2f(
                    Ratio(now.Transform.ScaleX, Captured.Transform.ScaleX),
                    Ratio(now.Transform.ScaleY, Captured.Transform.ScaleY)
                );
                return new RemainingShowing(offset, scale, now);

                static float Ratio(float a, float b) => b == 0 ? 1 : MathF.Abs(a / b);
            }

            /// <summary>Where the image is on the screen (not including the transition).</summary>
            public Edges GetScreenEdges(RemainingShowing remaining)
            {
                var size = new Vector2f(
                    DrawnRect.Width * remaining.Scale.X,
                    DrawnRect.Height * remaining.Scale.Y
                );
                var center = DrawnRect.Position + (DrawnRect.Size / 2f) + remaining.Offset;
                return ToEdges(new FloatRect(center - (size / 2f), size));
            }
        }

        /// <summary>Null if there isn't one captured.</summary>
        private OutgoingImage? Outgoing;

        private Transition? Current;
        private float Time = 0;
        private float EndTime = 0;
        private float Speed = 1;
        private int Iteration = 0;

        /// <summary>If true; there's no image coming in (vimage is closing).</summary>
        private bool Closing = false;

        /// <summary>Whether the transition has reached the end (when closing it stays there, so the image doesn't reappear).</summary>
        public bool Finished => Current == null || Time >= EndTime;

        /// <summary>Whether the image needs to be drawn by this (instead of being drawn normally).</summary>
        public bool Active => Current != null || Showing != null;

        /// <summary>Whether a transition between two images is playing.</summary>
        public bool InTransition => Current != null;

        /// <summary>Whether something is moving (so it needs to be updated every frame).</summary>
        public bool Animating => Current != null || Showing is { Finished: false };

        /// <summary>Draws the image going out (called before changing to the next image).</summary>
        /// <param name="size">Size of the overlay.</param>
        /// <param name="rect">Where the image is (relative to the overlay).</param>
        /// <param name="draw">Draws the image onto the target at a rect.</param>
        public void CaptureOutgoing(
            Vector2u size,
            IntRect rect,
            Action<IRenderTarget, FloatRect> draw
        )
        {
            if (!EnsureTexture(ref OutgoingTexture, ref OutgoingSprite, size))
                return;

            var captured = Showing?.Evaluate() ?? LayerState.Visible;
            var drawnRect = TransformRect(rect, captured.Transform, size);
            OutgoingTexture!.Clear(Color.Transparent);
            draw(OutgoingTexture, drawnRect);
            OutgoingTexture.Display();

            Outgoing = new OutgoingImage(rect, drawnRect, captured, Showing);
        }

        /// <summary>Starts transitioning from the captured image to the current one.</summary>
        /// <param name="duration">Milliseconds it should take (null = the transition's own duration).</param>
        public void Start(Transition transition, int iteration, int? duration = null)
        {
            if (Outgoing == null)
                Stop();
            else
                Play(transition, 0, transition.Duration, duration, iteration);
        }

        /// <summary>Starts bringing in the current image with nothing going out (when vimage opens).</summary>
        public void StartOpening(Transition transition, int? duration)
        {
            Outgoing = null;
            if (transition.Incoming is { } layer)
                Play(transition, layer.Delay, layer.End, duration);
        }

        /// <summary>Starts taking out the captured image with nothing coming in (when vimage closes).</summary>
        public void StartClosing(Transition transition, int? duration)
        {
            if (Outgoing == null || transition.Outgoing is not { } layer)
                return;
            Play(transition, layer.Delay, layer.End, duration);
            Closing = true;
        }

        private void Play(
            Transition transition,
            float start,
            float end,
            int? duration,
            int iteration = 0
        )
        {
            if (end <= start)
            {
                Stop();
                return;
            }
            Current = transition;
            Time = start;
            EndTime = end;
            Speed = duration is int ms ? (end - start) / Math.Max(1, ms) : 1;
            Iteration = iteration;
            Closing = false;
        }

        /// <summary>Starts the current image's showing animation.</summary>
        /// <param name="duration">Milliseconds the image will be shown for.</param>
        public void StartShowing(TransitionLayer? layer, float duration, int iteration) =>
            Showing = layer is null ? null : new ShowingAnimation(layer, duration, iteration);

        /// <summary>Advances the animations. Returns true if it needs to be redrawn.</summary>
        public bool Update(float deltaTime)
        {
            var redraw = false;
            if (Showing is { Finished: false })
            {
                Showing.Time += deltaTime;
                redraw = true;
            }
            if (Current != null)
            {
                Time += deltaTime * Speed;
                Outgoing?.Showing?.Time += deltaTime;
                if (Finished && !Closing)
                    Stop();
                redraw = true;
            }
            return redraw;
        }

        /// <summary>Stops the transition.</summary>
        public void Stop()
        {
            Current = null;
            Outgoing = null;
        }

        /// <summary>Draws the current image (and the previous one during a transition).</summary>
        /// <param name="target">The overlay window.</param>
        /// <param name="incomingRect">Where the current image is (relative to the overlay).</param>
        /// <param name="drawIncoming">Draws the current image onto the target at a rect.</param>
        public void Draw(
            RenderWindow target,
            IntRect incomingRect,
            Action<IRenderTarget, FloatRect> drawIncoming
        )
        {
            if (!Active)
                return;

            var size = target.Size;
            if (Closing && Current != null)
            {
                UseScreenView(target);
                var remaining = Outgoing?.GetRemainingShowing(size) ?? default;
                DrawOutgoing(target, Outgoing?.GetScreenEdges(remaining) ?? default);
                return;
            }

            var showing = Showing?.Evaluate() ?? LayerState.Visible;
            var incomingDrawnRect = TransformRect(incomingRect, showing.Transform, size);

            // Only moving/scaling - drawn straight onto the window (so it stays sharp)
            if (
                Current == null
                && showing.Transform.Rotate == 0
                && showing.Opacity >= 1
                && showing.Crop == default
            )
            {
                drawIncoming(target, incomingDrawnRect);
                return;
            }

            if (!EnsureTexture(ref IncomingTexture, ref IncomingSprite, size))
                return;

            // (redrawn every frame so animated images keep playing)
            IncomingTexture!.Clear(Color.Transparent);
            drawIncoming(IncomingTexture, incomingDrawnRect);
            IncomingTexture.Display();

            UseScreenView(target);

            // Both layers are animated relative to the area of both images (so different sized images stay lined up)
            var area = ToEdges(incomingDrawnRect);
            if (Current != null && Outgoing != null)
                area = area.Union(Outgoing.GetScreenEdges(Outgoing.GetRemainingShowing(size)));

            var outgoingOnTop = Current?.OutgoingOnTop == true;
            if (!outgoingOnTop)
                DrawOutgoing(target, area);
            DrawLayer(
                target,
                IncomingSprite!,
                area,
                incomingDrawnRect,
                Current?.CropsBoth == true ? area : ToEdges(incomingDrawnRect),
                Current?.Incoming?.Evaluate(Time, Iteration) ?? LayerState.Visible,
                new RemainingShowing(default, new Vector2f(1, 1), showing)
            );
            if (outgoingOnTop)
                DrawOutgoing(target, area);
        }

        /// <summary>Draws the previous image (if there is one).</summary>
        private void DrawOutgoing(RenderWindow target, Edges area)
        {
            if (Current == null || Outgoing == null)
                return;
            var remaining = Outgoing.GetRemainingShowing(target.Size);
            DrawLayer(
                target,
                OutgoingSprite!,
                area,
                Outgoing.DrawnRect,
                Current.CropsBoth ? area : Outgoing.GetScreenEdges(remaining),
                Current.Outgoing?.Evaluate(Time, Iteration) ?? LayerState.Visible,
                remaining
            );
        }

        private void UseScreenView(RenderWindow target)
        {
            var size = target.Size;
            ScreenView.Center = new Vector2f(size.X / 2f, size.Y / 2f);
            ScreenView.Size = (Vector2f)size;
            target.SetView(ScreenView);
        }

        private readonly record struct RemainingShowing(
            Vector2f Offset,
            Vector2f Scale,
            LayerState State
        );

        /// <param name="area">What moving by a percentage of the image is relative to (on the screen).</param>
        /// <param name="cropArea">What cropping by a percentage of the image is relative to (on the screen).</param>
        private static void DrawLayer(
            RenderWindow target,
            Sprite sprite,
            Edges area,
            FloatRect drawnRect,
            Edges cropArea,
            LayerState state,
            RemainingShowing remaining
        )
        {
            var opacity = state.Opacity * remaining.State.Opacity;
            if (opacity <= 0)
                return;

            var size = target.Size;
            var transform = state.Transform;
            var center = drawnRect.Position + (drawnRect.Size / 2f);
            var offset =
                GetPixelOffset(transform, new Vector2f(area.Width, area.Height), size)
                + remaining.Offset;
            var scale = new Vector2f(
                transform.ScaleX * remaining.Scale.X,
                transform.ScaleY * remaining.Scale.Y
            );
            var rotate = transform.Rotate + remaining.State.Transform.Rotate;

            // Keep it pixel perfect when it's only being moved
            if (scale.X == 1 && scale.Y == 1 && rotate == 0)
                offset = new Vector2f(MathF.Round(offset.X), MathF.Round(offset.Y));

            var visible = GetVisibleRect(size, cropArea, drawnRect, state.Crop, remaining);
            if (visible.Size.X <= 0 || visible.Size.Y <= 0)
                return;
            sprite.TextureRect = visible;

            // Transformed around the center of the image
            sprite.Origin = center - (Vector2f)visible.Position;
            sprite.Position = center + offset;
            sprite.Scale = scale;
            sprite.Rotation = rotate;

            // (every channel is scaled since the layer's colours are premultiplied by alpha)
            var alpha = (byte)MathF.Round(Math.Clamp(opacity, 0, 1) * 255);
            sprite.Color = new Color(alpha, alpha, alpha, alpha);

            target.Draw(sprite, new RenderStates(PremultipliedAlpha));
        }

        /// <summary>The part of a layer's texture to draw (if it's using a crop transition).</summary>
        private static IntRect GetVisibleRect(
            Vector2u size,
            Edges cropArea,
            FloatRect drawnRect,
            CropValue crop,
            RemainingShowing remaining
        )
        {
            var full = new IntRect(default, (Vector2i)size);
            if (crop == default && remaining.State.Crop == default)
                return full;

            var image = ToEdges(drawnRect);
            var center = drawnRect.Position + (drawnRect.Size / 2f);
            var screen = ToTextureEdges(new Edges(0, 0, size.X, size.Y));
            var visible = crop.Apply(ToTextureEdges(cropArea), screen)
                .Intersect(remaining.State.Crop.Apply(image, screen))
                .Intersect(new Edges(0, 0, size.X, size.Y));
            if (visible.IsEmpty)
                return default;

            // Rounded to avoid gap between two images cropped at the same location
            var topLeft = new Vector2i(
                (int)MathF.Floor(visible.Left),
                (int)MathF.Floor(visible.Top)
            );
            var bottomRight = new Vector2i(
                (int)MathF.Ceiling(visible.Right),
                (int)MathF.Ceiling(visible.Bottom)
            );
            return new IntRect(topLeft, bottomRight - topLeft);

            Edges ToTextureEdges(Edges edges) =>
                new(
                    ToTexture(edges.Left, center.X, remaining.Offset.X, remaining.Scale.X),
                    ToTexture(edges.Top, center.Y, remaining.Offset.Y, remaining.Scale.Y),
                    ToTexture(edges.Right, center.X, remaining.Offset.X, remaining.Scale.X),
                    ToTexture(edges.Bottom, center.Y, remaining.Offset.Y, remaining.Scale.Y)
                );

            static float ToTexture(float position, float center, float offset, float scale) =>
                scale == 0 ? position : ((position - center - offset) / scale) + center;
        }

        private static Edges ToEdges(FloatRect rect) =>
            new(rect.Left, rect.Top, rect.Left + rect.Width, rect.Top + rect.Height);

        private static Vector2f GetPixelOffset(
            TransformValue transform,
            Vector2f imageSize,
            Vector2u size
        ) =>
            new(
                transform.X.ToPixels(imageSize.X, size.X),
                transform.Y.ToPixels(imageSize.Y, size.Y)
            );

        /// <summary>Where an image is drawn when it's moved/scaled by a transform (around its center).</summary>
        private static FloatRect TransformRect(
            IntRect rect,
            TransformValue transform,
            Vector2u size
        )
        {
            if (transform == TransformValue.Identity)
                return new FloatRect((Vector2f)rect.Position, (Vector2f)rect.Size);

            var scaled = new Vector2f(
                rect.Size.X * MathF.Abs(transform.ScaleX),
                rect.Size.Y * MathF.Abs(transform.ScaleY)
            );
            var center =
                (Vector2f)rect.Position
                + ((Vector2f)rect.Size / 2f)
                + GetPixelOffset(transform, (Vector2f)rect.Size, size);
            return new FloatRect(center - (scaled / 2f), scaled);
        }

        /// <summary>Creates the texture (or recreates it if the overlay changed size).</summary>
        private static bool EnsureTexture(
            ref RenderTexture? texture,
            ref Sprite? sprite,
            Vector2u size
        )
        {
            if (size.X == 0 || size.Y == 0)
                return false;
            if (texture != null && texture.Size == size)
                return true;

            sprite?.Dispose();
            texture?.Dispose();
            try
            {
                texture = new RenderTexture(size);
            }
            catch (Exception)
            {
                texture = null;
                sprite = null;
                return false;
            }
            texture.Smooth = true;
            sprite = new Sprite(texture.Texture);
            return true;
        }

        /// <summary>Stops everything and frees the textures.</summary>
        public void Dispose()
        {
            Stop();
            Showing = null;
            OutgoingSprite?.Dispose();
            IncomingSprite?.Dispose();
            OutgoingTexture?.Dispose();
            IncomingTexture?.Dispose();
            OutgoingSprite = null;
            IncomingSprite = null;
            OutgoingTexture = null;
            IncomingTexture = null;
        }
    }
}
