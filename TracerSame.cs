using System;
using System.Numerics;

namespace DynamicLights
{
    /// <summary>
    /// The same look for every caliber, only sums. The game makes a tracer wider with the time since the shot, so
    /// a slow pistol round is already full size where a rifle round is still thin. And its rounds have bright or
    /// dull colors without a system: 5.56 red 0.43, 5.45 red 2.0, 9x19 green 1.5, rifle green 0.18. Here all
    /// follow 5.56 M856A1.
    /// </summary>
    internal static class TracerSame
    {
        // m/s, M856A1
        internal const float ReferenceSpeed = 940f;
        private const int Steps = 500;

        // the width grows until half of the flying time
        private const float GrowingShare = .5f;
        private static readonly float[] GrownWidth = new float[Steps + 1];
        private static bool _ready;
        private static readonly Vector3 Red = new Vector3(109f, 36f, 24f) / 255f;
        private static readonly Vector3 Green = new Vector3(.457f, 1.5f, .507f);

        /// <summary>curve: width of the game by part of the flying time.</summary>
        internal static void LearnWidths(Func<float, float> curve)
        {
            if (_ready)
            {
                return;
            }

            float widest = 0f;

            for (int step = 0; step <= Steps; step++)
            {
                widest = Math.Max(widest, curve(GrowingShare * step / Steps));
                GrownWidth[step] = widest;
            }

            _ready = widest > 0f;
        }

        /// <summary>How wide an M856A1 is after the same distance. Never wider than in the game.</summary>
        internal static float EvenWidth(float width, float speed)
        {
            if (!_ready || width <= 0f || speed >= ReferenceSpeed)
            {
                return width;
            }

            int low = 0;
            int high = Steps;

            while (low < high)
            {
                int middle = (low + high) / 2;

                if (GrownWidth[middle] < width)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            float step = low;

            if (low > 0 && GrownWidth[low] > GrownWidth[low - 1])
            {
                step = low - 1 + Math.Clamp((width - GrownWidth[low - 1]) / (GrownWidth[low] - GrownWidth[low - 1]), 0f,
                    1f);
            }

            step *= speed / ReferenceSpeed;
            int lowerStep = Math.Min((int)step, Steps - 1);
            return Math.Min(width, GrownWidth[lowerStep] + (GrownWidth[lowerStep + 1] - GrownWidth[lowerStep]) * (step
                - lowerStep));
        }

        // The colors of the game: red and tracerRed, green and tracerGreen, yellow and tracerYellow.
        private static readonly Vector3 GameTracerRed = new Vector3(2f, .235f, .235f);
        private static readonly Vector3 GameGreen = new Vector3(21f, 45f, 0f) / 255f;
        private static readonly Vector3 GameYellow = new Vector3(104f, 102f, 40f) / 255f;
        private static readonly Vector3 GameTracerYellow = new Vector3(2f, 1.311f, .573f);

        private static bool AreEqual(Vector3 first, Vector3 second) => Vector3.DistanceSquared(first, second) < 1e-4f;

        /// <summary>
        /// A bullet with a tracer. Signal flares and splinters are yellow and stay as they are. Any other color
        /// comes from another mod.
        /// </summary>
        internal static bool IsBulletColor(Vector3 color) => Math.Max(color.X, Math.Max(color.Y, color.Z)) > .02f
            && !AreEqual(color, GameYellow) && !AreEqual(color, GameTracerYellow);

        /// <summary>
        /// One red and one green, equally bright to the eye with the hot core. The colors of other mods (Colored
        /// Tracers) stay, only as bright as those two.
        /// </summary>
        internal static Vector3 EvenColor(Vector3 color, float core)
        {
            if (AreEqual(color, Red) || AreEqual(color, GameTracerRed))
            {
                return Red;
            }

            if (AreEqual(color, Green) || AreEqual(color, GameGreen))
            {
                color = Green;
            }

            return color * (VisibleBrightness(Red, core) / VisibleBrightness(color, core));
        }

        /// <summary>The light on the surroundings: green looks brighter than red at the same number.</summary>
        internal static float LightStrength(Vector3 color)
        {
            float brightest = Math.Max(color.X, Math.Max(color.Y, color.Z));
            return brightest <= 0f ? 1f : Math.Clamp(Luminance(Red) / Red.X / (Luminance(color) / brightest), .3f, 1f);
        }

        private static float Luminance(Vector3 color) => color.X * .2126f + color.Y * .7152f + color.Z * .0722f;

        // the core is 60 % white, see TracerLayers
        private static float VisibleBrightness(Vector3 color, float core) =>
            Luminance(color) + core * (.4f * Luminance(color) + .6f * Math.Max(color.X, Math.Max(color.Y, color.Z)));
    }
}
