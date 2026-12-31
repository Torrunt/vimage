using System.Text.Json;

namespace vimage.Common
{
    /// <summary>The slideshow transitions, loaded from the config or the defaults.</summary>
    public static class Transitions
    {
        public const string DefaultTransition = "ken-burns";

        public static List<TransitionConfig> Get(Config config) =>
            config.CustomTransitions ?? Defaults();

        public static List<TransitionConfig> Copy(List<TransitionConfig> transitions) =>
            JsonSerializer.Deserialize(
                Serialize(transitions),
                JsonContext.Default.ListTransitionConfig
            )!;

        public static bool AreDefaults(List<TransitionConfig> transitions) =>
            AreSame(transitions, Defaults());

        public static bool AreSame(List<TransitionConfig> a, List<TransitionConfig> b) =>
            Serialize(a) == Serialize(b);

        private static string Serialize(List<TransitionConfig> transitions) =>
            JsonSerializer.Serialize(transitions, JsonContext.Default.ListTransitionConfig);

        public static List<TransitionConfig> Defaults()
        {
            List<TransitionConfig> transitions =
            [
                new()
                {
                    Id = "ken-burns",
                    Incoming = FadeIn(1000),
                    Outgoing = FadeOut(1000),
                    Showing = new()
                    {
                        Easing = "linear",
                        Alternate = AlternateMode.Reverse,
                        Keyframes =
                        [
                            new()
                            {
                                At = 0,
                                X = 2,
                                Y = 1.5f,
                                Scale = 106,
                            },
                            new()
                            {
                                At = 100,
                                X = -2,
                                Y = -1.5f,
                                Scale = 112,
                            },
                        ],
                    },
                },
                new()
                {
                    Id = "fade",
                    Incoming = FadeIn(500),
                    Outgoing = FadeOut(500),
                },
                new()
                {
                    Id = "fade-through",
                    Incoming = FadeIn(300, "ease-out", delay: 300),
                    Outgoing = FadeOut(300, "ease-in"),
                },
                new() { Id = "fade-out", Outgoing = FadeOut(500) },
                Slide("slide-left", x: 100, outX: -100),
                Slide("slide-right", x: -100, outX: 100),
                Slide("slide-up", y: 100, outY: -100),
                Slide("slide-down", y: -100, outY: 100),
                new()
                {
                    Id = "zoom",
                    Incoming = Layer(
                        500,
                        "ease-out",
                        new KeyframeConfig { Opacity = 0, Scale = 85 }
                    ),
                    Outgoing = Layer(
                        500,
                        "ease-out",
                        new KeyframeConfig
                        {
                            At = 100,
                            Opacity = 0,
                            Scale = 115,
                        }
                    ),
                },
                new()
                {
                    Id = "grow",
                    Incoming = Layer(250, "0.16, 1, 0.3, 1", new KeyframeConfig { Scale = 0 }),
                    Outgoing = Layer(
                        100,
                        "0.16, 1, 0.3, 1",
                        new KeyframeConfig { At = 100, Scale = 0 }
                    ),
                },
                new()
                {
                    Id = "cover",
                    Incoming = Layer(
                        600,
                        "ease-out",
                        new KeyframeConfig { X = 100, XUnit = LengthUnit.Screen }
                    ),
                    Outgoing = FadeOut(600, "0.7, 0, 1, 1"),
                },
                new()
                {
                    Id = "wipe",
                    Incoming = Layer(
                        700,
                        "ease-in-out",
                        new KeyframeConfig { CropRight = 100, CropXUnit = LengthUnit.Screen }
                    ),
                    Outgoing = Layer(
                        700,
                        "ease-in-out",
                        new KeyframeConfig
                        {
                            At = 100,
                            CropLeft = 100,
                            CropXUnit = LengthUnit.Screen,
                        }
                    ),
                },
                new()
                {
                    Id = "curtain",
                    Incoming = Layer(
                        700,
                        "ease-in-out",
                        new KeyframeConfig
                        {
                            CropLeft = 50,
                            CropRight = 50,
                            CropXUnit = LengthUnit.Screen,
                        }
                    ),
                    Outgoing = FadeOut(700, "0.7, 0, 1, 1"),
                },
                new()
                {
                    Id = "box",
                    Incoming = Layer(
                        700,
                        "ease-in-out",
                        new KeyframeConfig
                        {
                            CropLeft = 50,
                            CropRight = 50,
                            CropXUnit = LengthUnit.Screen,
                            CropTop = 50,
                            CropBottom = 50,
                            CropYUnit = LengthUnit.Screen,
                        }
                    ),
                    Outgoing = FadeOut(700, "0.7, 0, 1, 1"),
                },
                new()
                {
                    Id = "pop",
                    Incoming = Layer(
                        450,
                        "0.34, 1.56, 0.64, 1",
                        new() { Opacity = 0, Scale = 60 },
                        new() { At = 40, Opacity = 100 }
                    ),
                    Outgoing = FadeOut(300, "ease-in"),
                },
                new()
                {
                    Id = "spin",
                    Alternate = AlternateMode.MirrorX,
                    Incoming = Layer(
                        700,
                        "0.2, 0.8, 0.3, 1.2",
                        new()
                        {
                            Opacity = 0,
                            Scale = 50,
                            Rotate = -90,
                        },
                        new() { At = 60, Opacity = 100 }
                    ),
                    Outgoing = Layer(
                        500,
                        "ease-in",
                        new KeyframeConfig
                        {
                            At = 100,
                            Opacity = 0,
                            Y = 50,
                            YUnit = LengthUnit.Screen,
                            Rotate = 10,
                        }
                    ),
                },
                new()
                {
                    Id = "drift",
                    Incoming = FadeIn(800),
                    Outgoing = FadeOut(800),
                    Showing = new()
                    {
                        Easing = "ease-in-out",
                        Alternate = AlternateMode.Reverse,
                        Keyframes =
                        [
                            new() { X = -3, Scale = 108 },
                            new()
                            {
                                At = 100,
                                X = 3,
                                Scale = 108,
                            },
                        ],
                    },
                },
            ];
            foreach (var transition in transitions)
                transition.Name = Translations.Get("DefaultTransition." + transition.Id);
            return transitions;
        }

        private static LayerConfig Layer(
            int duration,
            string easing,
            params List<KeyframeConfig> keyframes
        ) =>
            new()
            {
                Duration = duration,
                Easing = easing,
                Keyframes = keyframes,
            };

        private static LayerConfig FadeIn(
            int duration,
            string easing = "ease-in-out",
            int delay = 0
        ) =>
            new()
            {
                Duration = duration,
                Delay = delay,
                Easing = easing,
                Keyframes = [new() { Opacity = 0 }],
            };

        private static LayerConfig FadeOut(int duration, string easing = "ease-in-out") =>
            Layer(duration, easing, new KeyframeConfig { At = 100, Opacity = 0 });

        private static TransitionConfig Slide(
            string id,
            float? x = null,
            float? y = null,
            float? outX = null,
            float? outY = null
        ) =>
            new()
            {
                Id = id,
                Incoming = Layer(
                    600,
                    "ease-in-out",
                    new KeyframeConfig
                    {
                        X = x,
                        XUnit = LengthUnit.Screen,
                        Y = y,
                        YUnit = LengthUnit.Screen,
                    }
                ),
                Outgoing = Layer(
                    600,
                    "ease-in-out",
                    new KeyframeConfig
                    {
                        At = 100,
                        X = outX,
                        XUnit = LengthUnit.Screen,
                        Y = outY,
                        YUnit = LengthUnit.Screen,
                    }
                ),
            };
    }
}
