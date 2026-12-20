using System;
using SFML.System;

namespace vimage.Core
{
    internal static class MathUtils
    {
        public static float Lerp(float a, float b, float by) => a + (b - a) * by;

        public static Vector2f Lerp(Vector2f a, Vector2f b, float by) =>
            new(Lerp(a.X, b.X, by), Lerp(a.Y, b.Y, by));

        /// <summary>Lerp amount for this tick that gives the same easing regardless of the tick rate.</summary>
        /// <param name="speed">Fraction of the remaining distance to cover per frame (at 60 fps).</param>
        /// <param name="deltaTime">Milliseconds since the last tick.</param>
        public static float LerpFactor(float speed, float deltaTime) =>
            1 - MathF.Pow(1 - speed, deltaTime / (1000f / 60f));

        /// <summary>Converts an animation speed setting (1-100%) to a fraction (0.01-1).</summary>
        public static float ToSpeed(int percent) => Math.Clamp(percent, 1, 100) / 100f;
    }
}
