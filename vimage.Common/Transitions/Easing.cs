using System.Globalization;

namespace vimage.Common
{
    /// <summary>A cubic Bézier curve from (0,0) to (1,1) with the control points (X1,Y1) and (X2,Y2).</summary>
    public readonly record struct BezierCurve(float X1, float Y1, float X2, float Y2)
    {
        /// <summary>The 4 numbers, in the format that <see cref="Easing.Parse"/> supports.</summary>
        public override string ToString() =>
            string.Create(
                CultureInfo.InvariantCulture,
                $"{X1:0.####}, {Y1:0.####}, {X2:0.####}, {Y2:0.####}"
            );
    }

    /// <summary>Easing functions like CSS.</summary>
    public static class Easing
    {
        private static readonly OrderedDictionary<string, BezierCurve> Presets = new(
            StringComparer.OrdinalIgnoreCase
        )
        {
            ["linear"] = new(0, 0, 1, 1),
            ["ease"] = new(0.25f, 0.1f, 0.25f, 1),
            ["ease-in"] = new(0.42f, 0, 1, 1),
            ["ease-out"] = new(0, 0, 0.58f, 1),
            ["ease-in-out"] = new(0.42f, 0, 0.58f, 1),
        };

        public const string DefaultName = "ease";
        public static BezierCurve Default => Presets[DefaultName];

        public static IEnumerable<string> PresetNames => Presets.Keys;

        /// <summary>Name of the preset with the same curve.</summary>
        public static string? FindPreset(BezierCurve? curve) =>
            Presets.FirstOrDefault(p => p.Value == curve).Key;

        /// <summary>Parses the name of a preset or the 4 numbers of a cubic Bézier curve (eg: "0.34, 1.56, 0.64, 1").</summary>
        public static BezierCurve? Parse(string? text)
        {
            if (text is null)
                return null;
            if (Presets.TryGetValue(text.Trim(), out var preset))
                return preset;

            var parts = text.Split(',');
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
            return new BezierCurve(points[0], points[1], points[2], points[3]);
        }

        /// <summary>Makes the easing function for a curve.</summary>
        /// <remarks>Based on WebKit's UnitBezier (https://github.com/WebKit/WebKit/blob/main/Source/WebCore/platform/graphics/UnitBezier.h).</remarks>
        public static Func<float, float> CubicBezier(BezierCurve curve)
        {
            var (x1, y1, x2, y2) = curve;
            x1 = Math.Clamp(x1, 0, 1);
            x2 = Math.Clamp(x2, 0, 1);

            // Straight line
            if (x1 == y1 && x2 == y2)
                return x => x;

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
