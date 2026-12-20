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
        /// <param name="duration">Milliseconds to cover 99% of the distance (0 = instant).</param>
        /// <param name="deltaTime">Milliseconds since the last tick.</param>
        public static float LerpFactor(float duration, float deltaTime) =>
            duration <= 0 ? 1 : 1 - MathF.Pow(0.01f, deltaTime / duration);
    }
}
