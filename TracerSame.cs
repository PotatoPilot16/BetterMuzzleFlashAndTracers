using System;
using System.Numerics;

namespace DynamicLights
{
    /// <summary>
    /// The same look for every caliber, only sums. The game makes a tracer wider with the time since the shot, so a slow pistol round is already full size where a rifle round is still
    /// thin. And its rounds have bright or dull colors without a system: 5.56 red 0.43, 5.45 red 2.0, 9x19 green 1.5, rifle green 0.18. Here all follow 5.56 M856A1.
    /// </summary>
    internal static class TracerSame
    {
        internal const float Pace = 940f; // m/s, M856A1
        private const int Steps = 500; private const float Part = .5f; // the width grows until half of the flying time
        private static readonly float[] Grown = new float[Steps + 1]; private static bool _ready;
        private static readonly Vector3 Red = new Vector3(109f, 36f, 24f) / 255f, Green = new Vector3(.457f, 1.5f, .507f);

        /// <summary>curve: width of the game by part of the flying time.</summary>
        internal static void Learn(Func<float, float> curve)
        {
            if (_ready) return; float most = 0f; for (int i = 0; i <= Steps; i++) { most = Math.Max(most, curve(Part * i / Steps)); Grown[i] = most; } _ready = most > 0f;
        }

        /// <summary>How wide an M856A1 is after the same distance. Never wider than in the game.</summary>
        internal static float Width(float width, float speed)
        {
            if (!_ready || width <= 0f || speed >= Pace) return width; int low = 0, high = Steps; while (low < high) { int mid = (low + high) / 2; if (Grown[mid] < width) low = mid + 1; else high = mid; }
            float at = low; if (low > 0 && Grown[low] > Grown[low - 1]) at = low - 1 + Math.Clamp((width - Grown[low - 1]) / (Grown[low] - Grown[low - 1]), 0f, 1f);
            at *= speed / Pace; int i = Math.Min((int)at, Steps - 1); return Math.Min(width, Grown[i] + (Grown[i + 1] - Grown[i]) * (at - i));
        }

        // The colors of the game: red and tracerRed, green and tracerGreen, yellow and tracerYellow.
        private static readonly Vector3 Red2 = new Vector3(2f, .235f, .235f), Green1 = new Vector3(21f, 45f, 0f) / 255f, Yellow = new Vector3(104f, 102f, 40f) / 255f, Yellow2 = new Vector3(2f, 1.311f, .573f);
        private static bool Is(Vector3 a, Vector3 b) => Vector3.DistanceSquared(a, b) < 1e-4f;

        /// <summary>A bullet with a tracer. Signal flares and splinters are yellow and stay as they are. Any other color comes from another mod.</summary>
        internal static bool Fits(Vector3 c) => Math.Max(c.X, Math.Max(c.Y, c.Z)) > .02f && !Is(c, Yellow) && !Is(c, Yellow2);

        /// <summary>One red and one green, equally bright to the eye with the hot core. The colors of other mods (Colored Tracers) stay, only as bright as those two.</summary>
        internal static Vector3 Color(Vector3 c, float core)
        {
            if (Is(c, Red) || Is(c, Red2)) return Red; if (Is(c, Green) || Is(c, Green1)) c = Green; return c * (Strength(Red, core) / Strength(c, core));
        }

        /// <summary>The light on the surroundings: green looks brighter than red at the same number.</summary>
        internal static float Light(Vector3 c) { float top = Math.Max(c.X, Math.Max(c.Y, c.Z)); return top <= 0f ? 1f : Math.Clamp(Bright(Red) / Red.X / (Bright(c) / top), .3f, 1f); }

        private static float Bright(Vector3 c) => c.X * .2126f + c.Y * .7152f + c.Z * .0722f;
        private static float Strength(Vector3 c, float core) => Bright(c) + core * (.4f * Bright(c) + .6f * Math.Max(c.X, Math.Max(c.Y, c.Z))); // the core is 60 % white, see TracerLayers
    }
}