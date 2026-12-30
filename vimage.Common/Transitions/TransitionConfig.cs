using System.Text.Json.Serialization;

namespace vimage.Common
{
    /// <summary>Instructions for a slideshow transition.</summary>
    public sealed class TransitionConfig
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";

        public LayerConfig? Incoming { get; set; }
        public LayerConfig? Outgoing { get; set; }
        public LayerConfig? Showing { get; set; }
        public bool OutgoingOnTop { get; set; }
        public AlternateMode Alternate { get; set; }

        public Transition ToTransition() =>
            new(
                Id,
                Name,
                Incoming?.ToLayer(LayerConfig.DefaultDuration, Alternate),
                Outgoing?.ToLayer(LayerConfig.DefaultDuration, Alternate),
                Showing?.ToLayer(defaultDuration: null, Showing.Alternate),
                OutgoingOnTop && Outgoing is not null
            );
    }

    /// <summary>An animation in a transition (incoming, outgoing or showing).</summary>
    public sealed class LayerConfig
    {
        public const int DefaultDuration = 500;

        public int? Duration { get; set; }
        public int Delay { get; set; }
        public string? Easing { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public AlternateMode Alternate { get; set; }

        public List<KeyframeConfig> Keyframes { get; set; } = [];

        internal TransitionLayer ToLayer(int? defaultDuration, AlternateMode alternate) =>
            new(
                [.. (Keyframes ?? []).OrderBy(k => k.At).Select(k => k.ToKeyframe())],
                Duration ?? defaultDuration,
                Delay,
                Common.Easing.CubicBezier(Common.Easing.Parse(Easing) ?? Common.Easing.Default),
                alternate
            );
    }

    /// <summary>How a layer looks at a point in its animation.</summary>
    public sealed class KeyframeConfig
    {
        public float At { get; set; }
        public float? Opacity { get; set; }
        public float? X { get; set; }
        public float? Y { get; set; }
        public float? Scale { get; set; }
        public float? ScaleX { get; set; }
        public float? ScaleY { get; set; }
        public float? Rotate { get; set; }
        public float? CropLeft { get; set; }
        public float? CropTop { get; set; }
        public float? CropRight { get; set; }
        public float? CropBottom { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public LengthUnit XUnit { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public LengthUnit YUnit { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public LengthUnit CropXUnit { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public LengthUnit CropYUnit { get; set; }

        internal Keyframe ToKeyframe() =>
            new(
                Math.Clamp(At / 100, 0, 1),
                Opacity / 100,
                ToLength(X, XUnit),
                ToLength(Y, YUnit),
                Scale is null && ScaleX is null
                    ? null
                    : (Scale ?? 100) / 100 * ((ScaleX ?? 100) / 100),
                Scale is null && ScaleY is null
                    ? null
                    : (Scale ?? 100) / 100 * ((ScaleY ?? 100) / 100),
                Rotate,
                ToLength(CropLeft, CropXUnit),
                ToLength(CropTop, CropYUnit),
                ToLength(CropRight, CropXUnit),
                ToLength(CropBottom, CropYUnit)
            );

        private static Length? ToLength(float? value, LengthUnit unit) =>
            value is float v ? Length.From(v, unit) : null;
    }
}
