using System.Globalization;

namespace vimage.Common
{
    /// <summary>Easing functions like CSS.</summary>
    public static class Easing
    {
        public static readonly Func<float, float> Linear = t => t;
        public static readonly Func<float, float> Ease = CubicBezier(0.25f, 0.1f, 0.25f, 1f);
        public static readonly Func<float, float> EaseIn = CubicBezier(0.42f, 0f, 1f, 1f);
        public static readonly Func<float, float> EaseOut = CubicBezier(0f, 0f, 0.58f, 1f);
        public static readonly Func<float, float> EaseInOut = CubicBezier(0.42f, 0f, 0.58f, 1f);

        /// <summary>Names of the easings that <see cref="Parse"/> supports.</summary>
        public static readonly string[] Names =
        [
            "linear",
            "ease",
            "ease-in",
            "ease-out",
            "ease-in-out",
        ];

        private static Func<float, float>? GetPreset(string? text) =>
            text?.Trim().ToLowerInvariant() switch
            {
                "linear" => Linear,
                "ease" => Ease,
                "ease-in" => EaseIn,
                "ease-out" => EaseOut,
                "ease-in-out" => EaseInOut,
                _ => null,
            };

        /// <summary>Parses the name of an easing preset or the 4 numbers of a cubic Bézier curve (eg: "0.34, 1.56, 0.64, 1").</summary>
        public static Func<float, float>? Parse(string? text)
        {
            if (GetPreset(text) is { } preset)
                return preset;

            var parts = text?.Split(',') ?? [];
            if (parts.Length != 4)
                return null;
            var points = new float[4];
            for (int i = 0; i < 4; i++)
            {
                if (
                    !float.TryParse(
                        parts[i],
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out points[i]
                    ) || !float.IsFinite(points[i])
                )
                    return null;
            }
            return CubicBezier(points[0], points[1], points[2], points[3]);
        }

        /// <summary>A cubic Bézier curve from (0,0) to (1,1) with the control points (x1,y1) and (x2,y2).</summary>
        /// <remarks>Based on WebKit's UnitBezier (https://github.com/WebKit/WebKit/blob/main/Source/WebCore/platform/graphics/UnitBezier.h).</remarks>
        public static Func<float, float> CubicBezier(float x1, float y1, float x2, float y2)
        {
            x1 = Math.Clamp(x1, 0, 1);
            x2 = Math.Clamp(x2, 0, 1);

            float cx = 3 * x1;
            float bx = (3 * (x2 - x1)) - cx;
            float ax = 1 - cx - bx;
            float cy = 3 * y1;
            float by = (3 * (y2 - y1)) - cy;
            float ay = 1 - cy - by;

            float SampleX(float t) => ((((ax * t) + bx) * t) + cx) * t;
            float SampleY(float t) => ((((ay * t) + by) * t) + cy) * t;
            float SlopeX(float t) => (((3 * ax * t) + (2 * bx)) * t) + cx;

            float SolveT(float x)
            {
                // Newton-Raphson
                float t = x;
                for (int i = 0; i < 8; i++)
                {
                    float error = SampleX(t) - x;
                    if (MathF.Abs(error) < 1e-5f)
                        return t;
                    float slope = SlopeX(t);
                    if (MathF.Abs(slope) < 1e-6f)
                        break;
                    t -= error / slope;
                }

                // Fall back to bisection
                float low = 0;
                float high = 1;
                t = x;
                for (int i = 0; i < 32; i++)
                {
                    float value = SampleX(t);
                    if (MathF.Abs(value - x) < 1e-5f)
                        break;
                    if (value < x)
                        low = t;
                    else
                        high = t;
                    t = (low + high) / 2;
                }
                return t;
            }

            return x =>
                x <= 0 ? 0
                : x >= 1 ? 1
                : SampleY(SolveT(x));
        }
    }
}
