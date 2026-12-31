using System.Text.Json.Serialization;

namespace vimage.Common
{
    /// <summary>
    /// Percentage of either the image or the screen's width/height.
    /// During a transition, "Image" is the area covering both images, so that different sized images stay lined up.
    /// If only one of the images is cropped, its crop is relative to just that image.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter<LengthUnit>))]
    public enum LengthUnit
    {
        Image,
        Screen,
    }

    /// <summary>Options to alternate how a transition plays.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AlternateMode>))]
    public enum AlternateMode
    {
        None,
        Reverse,
        MirrorX,
        MirrorY,
        MirrorXY,
    }

    /// <summary>A percent of the image's size plus a percent of the screen's size.</summary>
    public readonly record struct Length(float Image, float Screen)
    {
        public static Length Lerp(Length a, Length b, float t) =>
            new(Transition.Lerp(a.Image, b.Image, t), Transition.Lerp(a.Screen, b.Screen, t));

        public static Length From(float value, LengthUnit unit) =>
            unit == LengthUnit.Screen ? new(0, value) : new(value, 0);

        public static Length operator -(Length length) => new(-length.Image, -length.Screen);

        public float ToPixels(float imageSize, float screenSize) =>
            (Image / 100f * imageSize) + (Screen / 100f * screenSize);
    }

    /// <summary>How a layer is moved, rotated and scaled (in that order, around its center).</summary>
    public readonly record struct TransformValue(
        Length X,
        Length Y,
        float ScaleX,
        float ScaleY,
        float Rotate
    )
    {
        public static readonly TransformValue Identity = new(default, default, 1, 1, 0);

        public TransformValue Mirrored(bool x, bool y) =>
            this with
            {
                X = x ? -X : X,
                Y = y ? -Y : Y,
                Rotate = x != y ? -Rotate : Rotate,
            };
    }

    /// <summary>Four sides of a rectangle for crop transitions.</summary>
    public readonly record struct Edges(float Left, float Top, float Right, float Bottom)
    {
        public bool IsEmpty => Right <= Left || Bottom <= Top;
        public float Width => Right - Left;
        public float Height => Bottom - Top;

        /// <summary>The smallest rectangle that contains both.</summary>
        public Edges Union(Edges other)
        {
            if (IsEmpty)
                return other;
            if (other.IsEmpty)
                return this;
            return new(
                Math.Min(Left, other.Left),
                Math.Min(Top, other.Top),
                Math.Max(Right, other.Right),
                Math.Max(Bottom, other.Bottom)
            );
        }

        public Edges Intersect(Edges other) =>
            new(
                Math.Max(Left, other.Left),
                Math.Max(Top, other.Top),
                Math.Min(Right, other.Right),
                Math.Min(Bottom, other.Bottom)
            );
    }

    public readonly record struct CropValue(Length Left, Length Top, Length Right, Length Bottom)
    {
        public Edges Apply(Edges image, Edges screen)
        {
            return new(
                Near(Left, image.Left, image.Right, screen.Left, screen.Right),
                Near(Top, image.Top, image.Bottom, screen.Top, screen.Bottom),
                -Near(Right, -image.Right, -image.Left, -screen.Right, -screen.Left),
                -Near(Bottom, -image.Bottom, -image.Top, -screen.Bottom, -screen.Top)
            );

            static float Near(
                Length crop,
                float imageStart,
                float imageEnd,
                float screenStart,
                float screenEnd
            )
            {
                var edge = imageStart + (crop.Image / 100f * (imageEnd - imageStart));
                return crop.Screen == 0
                    ? edge
                    : Math.Max(
                        edge,
                        screenStart + (crop.Screen / 100f * (screenEnd - screenStart))
                    );
            }
        }

        public CropValue Mirrored(bool x, bool y) =>
            new(x ? Right : Left, y ? Bottom : Top, x ? Left : Right, y ? Top : Bottom);
    }

    /// <summary>How a layer (the incoming or outgoing image) looks at a point in time.</summary>
    public readonly record struct LayerState(
        float Opacity,
        TransformValue Transform,
        CropValue Crop = default
    )
    {
        public static readonly LayerState Visible = new(1, TransformValue.Identity);
    }

    /// <summary>How a layer looks at a point in its animation (null properties aren't set by it).</summary>
    /// <param name="Offset">Where the keyframe is in the animation (0-1).</param>
    public sealed record Keyframe(
        float Offset,
        float? Opacity,
        Length? X,
        Length? Y,
        float? ScaleX,
        float? ScaleY,
        float? Rotate,
        Length? CropLeft,
        Length? CropTop,
        Length? CropRight,
        Length? CropBottom
    );

    /// <summary>An animation in a transition (incoming, outgoing or showing).</summary>
    public sealed class TransitionLayer(
        IReadOnlyList<Keyframe> keyframes,
        float? duration,
        float delay,
        Func<float, float> easing,
        AlternateMode alternate = AlternateMode.None
    )
    {
        public float Duration { get; } = Math.Max(0, duration ?? 0);
        public float Delay { get; } = delay;
        public bool AutoDuration { get; } = duration is null;
        public AlternateMode Alternate { get; } = alternate;

        public float End => Delay + Duration;

        public bool HasCrop { get; } =
            keyframes.Any(k =>
                (k.CropLeft ?? k.CropTop ?? k.CropRight ?? k.CropBottom) is not null
            );

        private readonly Track<float> Opacity = new(keyframes, k => k.Opacity, 1, easing);
        private readonly Track<Length> MoveX = new(keyframes, k => k.X, default, easing);
        private readonly Track<Length> MoveY = new(keyframes, k => k.Y, default, easing);
        private readonly Track<float> ScaleX = new(keyframes, k => k.ScaleX, 1, easing);
        private readonly Track<float> ScaleY = new(keyframes, k => k.ScaleY, 1, easing);
        private readonly Track<float> Rotate = new(keyframes, k => k.Rotate, 0, easing);
        private readonly Track<Length> CropL = new(keyframes, k => k.CropLeft, default, easing);
        private readonly Track<Length> CropT = new(keyframes, k => k.CropTop, default, easing);
        private readonly Track<Length> CropR = new(keyframes, k => k.CropRight, default, easing);
        private readonly Track<Length> CropB = new(keyframes, k => k.CropBottom, default, easing);

        /// <summary>How the layer looks at a time (in milliseconds since the transition started).</summary>
        /// <param name="iteration">Number of the image being shown (used to alternate the direction).</param>
        /// <param name="autoDuration">Milliseconds to use if AutoDuration.</param>
        public LayerState Evaluate(float time, int iteration = 0, float autoDuration = 0)
        {
            var progress = GetProgress(time, iteration, autoDuration);
            var transform = new TransformValue(
                MoveX.Evaluate(progress, Length.Lerp),
                MoveY.Evaluate(progress, Length.Lerp),
                ScaleX.Evaluate(progress, Transition.Lerp),
                ScaleY.Evaluate(progress, Transition.Lerp),
                Rotate.Evaluate(progress, Transition.Lerp)
            );
            var crop = new CropValue(
                CropL.Evaluate(progress, Length.Lerp),
                CropT.Evaluate(progress, Length.Lerp),
                CropR.Evaluate(progress, Length.Lerp),
                CropB.Evaluate(progress, Length.Lerp)
            );
            if (IsAlternated(iteration))
            {
                var x = Alternate is AlternateMode.MirrorX or AlternateMode.MirrorXY;
                var y = Alternate is AlternateMode.MirrorY or AlternateMode.MirrorXY;
                transform = transform.Mirrored(x, y);
                crop = crop.Mirrored(x, y);
            }
            return new LayerState(
                Math.Clamp(Opacity.Evaluate(progress, Transition.Lerp), 0, 1),
                transform,
                crop
            );
        }

        private bool IsAlternated(int iteration) =>
            Alternate != AlternateMode.None && iteration % 2 != 0;

        public float GetProgress(float time, int iteration = 0, float autoDuration = 0)
        {
            var duration = GetDuration(autoDuration);
            float progress =
                duration <= 0
                    ? (time >= Delay ? 1 : 0)
                    : Math.Clamp((time - Delay) / duration, 0, 1);
            return Alternate == AlternateMode.Reverse && IsAlternated(iteration)
                ? 1 - progress
                : progress;
        }

        /// <summary>Milliseconds the animation takes (not including the delay).</summary>
        public float GetDuration(float autoDuration = 0) =>
            AutoDuration ? Math.Max(0, autoDuration - Delay) : Duration;

        public float GetEnd(float autoDuration = 0) => Delay + GetDuration(autoDuration);

        /// <summary>The keyframes of a property.</summary>
        private sealed class Track<T>
            where T : struct
        {
            private readonly float[] Offsets;
            private readonly T[] Values;
            private readonly Func<float, float> Easing;

            public Track(
                IReadOnlyList<Keyframe> keyframes,
                Func<Keyframe, T?> get,
                T baseValue,
                Func<float, float> easing
            )
            {
                List<(float Offset, T Value)> points = [];
                foreach (var keyframe in keyframes)
                {
                    if (get(keyframe) is T value)
                        points.Add((keyframe.Offset, value));
                }

                // Missing from/to keyframes use the image's normal state
                if (points.Count == 0 || points[0].Offset > 0)
                    points.Insert(0, (0, baseValue));
                if (points[^1].Offset < 1)
                    points.Add((1, baseValue));

                Offsets = [.. points.Select(p => p.Offset)];
                Values = [.. points.Select(p => p.Value)];
                Easing = easing;
            }

            public T Evaluate(float progress, Func<T, T, float, T> lerp)
            {
                if (progress <= Offsets[0])
                    return Values[0];
                for (int i = 0; i < Offsets.Length - 1; i++)
                {
                    if (progress > Offsets[i + 1])
                        continue;
                    var length = Offsets[i + 1] - Offsets[i];
                    var local = length <= 0 ? 1 : (progress - Offsets[i]) / length;
                    return lerp(Values[i], Values[i + 1], Easing(local));
                }
                return Values[^1];
            }
        }
    }

    public sealed class Transition(
        string id,
        string name,
        TransitionLayer? incoming,
        TransitionLayer? outgoing,
        TransitionLayer? showing = null,
        bool outgoingOnTop = false
    )
    {
        public string Id { get; } = id;
        public string Name { get; } = name;

        /// <summary>Animation of the image coming in (null = shown straight away).</summary>
        public TransitionLayer? Incoming { get; } = incoming;

        /// <summary>Animation of the image going out (null = stays until the transition finishes).</summary>
        public TransitionLayer? Outgoing { get; } = outgoing;

        /// <summary>Animation of the image for the whole time it's shown (eg: pan & zoom).</summary>
        public TransitionLayer? Showing { get; } = showing;

        /// <summary>If true; the previous image is drawn on top of the next one.</summary>
        public bool OutgoingOnTop { get; } = outgoingOnTop;

        /// <summary>Whether both images are cropped.</summary>
        public bool CropsBoth { get; } = incoming?.HasCrop == true && outgoing?.HasCrop == true;

        /// <summary>Milliseconds until the incoming and outgoing layers have finished animating.</summary>
        public float Duration { get; } = Math.Max(incoming?.End ?? 0, outgoing?.End ?? 0);

        internal static float Lerp(float a, float b, float t) => a + ((b - a) * t);
    }
}
