using System;

namespace DynamicLights
{
    /// <summary>
    /// How a tracer flickers after it has bounced off something, and how it goes out once its charge is used up,
    /// only sums. It flickers and sputters like the tracers that burn off in a hole, see HitShape.
    /// </summary>
    internal static class TracerBurnout
    {
        // s, from full brightness to dark
        internal const float FadeTime = 1f;

        // the share of the brightness that comes and goes
        private const float BounceFlicker = .3f;
        private const float LastFlicker = .5f;

        /// <summary>
        /// Share of the brightness. flightTime: s since the shot, over all bounces. burnsFor: s, the setting; 0:
        /// for as long as the game shows it. clock: s, any clock that runs on. seed: another one for every bullet.
        /// </summary>
        internal static float Brightness(float flightTime, bool flickers, float burnsFor, float clock, float seed)
        {
            float left = 1f;

            if (burnsFor > 0f && flightTime > burnsFor)
            {
                left = Math.Max(0f, 1f - (flightTime - burnsFor) / FadeTime);
            }

            float unsteady = Math.Max(flickers ? BounceFlicker : 0f, LastFlicker * (1f - left));

            if (left <= 0f || unsteady <= 0f)
            {
                return left;
            }

            float flicker = .5f + .5f * MathF.Sin(clock * 41f + seed) * MathF.Sin(clock * 67f + seed * 2.3f);

            // sputters now and then, but only while it goes out
            bool sputters = left < 1f && MathF.Sin(clock * 9f + seed) > .82f;
            return left * (1f - unsteady + unsteady * flicker) * (sputters ? .55f : 1f);
        }
    }
}
