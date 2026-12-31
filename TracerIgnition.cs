using System;

namespace DynamicLights
{
    /// <summary>
    /// A tracer catches fire in the barrel and needs some meters until it burns at full brightness, only sums.
    /// flown: m, from the gun, over all bounces. fullAfter: m, the setting; 0: at full brightness at once.
    /// </summary>
    internal static class TracerIgnition
    {
        // right at the muzzle, a share of the full brightness
        private const float Faintest = .08f;

        /// <summary>Share of the full brightness, for streak and light.</summary>
        internal static float Brightness(float flown, float fullAfter)
        {
            if (fullAfter <= 0f || flown >= fullAfter)
            {
                return 1f;
            }

            float share = Math.Max(0f, flown) / fullAfter;
            return Faintest + (1f - Faintest) * share * share;
        }

        /// <summary>
        /// m, how far a streak may reach back. First over half of the way, so that it grows, and later not into the
        /// stretch where the tracer was still faint.
        /// </summary>
        internal static float LongestStreak(float flown, float fullAfter)
        {
            if (fullAfter <= 0f)
            {
                return float.MaxValue;
            }

            float way = Math.Max(0f, flown);
            return way - Math.Min(way * .5f, fullAfter);
        }
    }
}
