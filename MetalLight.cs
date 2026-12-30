using System;
using System.Collections.Generic;
using EFT.Ballistics;
#if SPT41
using Systems.Effects;
#else
using Il2CppSystems.Effects;
#endif
using JsonType;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// Where a bullet hits metal, the game shows a white flash, a picture 30 to 80 cm wide, more than twice as
    /// bright as white. The glow of the camera makes a round spot of it that hides the sparks. It is left out
    /// here, only on metal, and the sparks and their small burst stay. The light 5 cm in front of the metal is
    /// off too, and TracerHit has one instead that only shines away from it. At 100 percent everything stays as
    /// in the game.
    /// </summary>
    internal static class MetalLight
    {
        private static readonly List<Effects.Effect> MetalEffects = new List<Effects.Effect>();
        private static readonly List<(Effects.Effect.ParticleSys It, Vector2 Own)> Flashes =
            new List<(Effects.Effect.ParticleSys, Vector2)>();
        private static Effects _effects;
        private static float _nextSearch;
        private static bool _broken;
        private static bool _switchedOff;

        /// <summary>
        /// The intensity for this share of the light: the game counts intensity like a color on the screen, half
        /// the number is about a fifth of the light.
        /// </summary>
        internal static float IntensityFor(float percent) => Mathf.Pow(Mathf.Clamp01(percent * .01f), 1f / 2.2f);

        internal static bool IsMetal(MaterialType material) => material == MaterialType.MetalThin
            || material == MaterialType.MetalThick || material == MaterialType.MetalNoDecal
            || material == MaterialType.GarbageMetal || material == MaterialType.Grate;

        /// <summary>The light of the game on metal is off, ours has to do it.</summary>
        internal static bool Replaced => _switchedOff && MetalEffects.Count > 0;

        /// <summary>A raid begins or ends: the game has another list then.</summary>
        internal static void Restore()
        {
            try
            {
                if (_switchedOff)
                {
                    foreach (var effect in MetalEffects)
                    {
                        if (effect != null)
                        {
                            effect.Light = true;
                        }
                    }
                }

                if (_switchedOff)
                {
                    foreach (var flash in Flashes)
                    {
                        flash.It.Distance = flash.Own;
                    }
                }
            }
            catch (Exception)
            {
            }

            MetalEffects.Clear();
            Flashes.Clear();
            _switchedOff = false;
            _effects = null;
            _nextSearch = 0f;
        }

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_broken)
            {
                return;
            }

            try
            {
                if (_effects == null)
                {
                    MetalEffects.Clear();
                    Flashes.Clear();
                    _switchedOff = false;

                    if (Time.unscaledTime < _nextSearch)
                    {
                        return;
                    }

                    _nextSearch = Time.unscaledTime + 2f;
                    int listCount = 0;

                    // every one there is, not just the first
                    foreach (var effects in UnityEngine.Object.FindObjectsByType<Effects>(FindObjectsInactive.Include,
                        FindObjectsSortMode.None))
                    {
                        if (effects == null || effects.EffectsArray == null)
                        {
                            continue;
                        }

                        listCount++;

                        if (_effects == null || effects.isActiveAndEnabled)
                        {
                            _effects = effects;
                        }

                        foreach (var effect in effects.EffectsArray)
                        {
                            if (effect == null || !effect.Light || effect.LightRange > 4f
                                || effect.MaterialTypes == null)
                            {
                                continue;
                            }

                            bool isMetal = false;

                            foreach (var material in effect.MaterialTypes)
                            {
                                isMetal |= IsMetal(material);
                            }

                            if (!isMetal)
                            {
                                continue;
                            }

                            // a larger one is an explosion
                            MetalEffects.Add(effect);

                            if (effect.Particles != null)
                            {
                                foreach (var particle in effect.Particles)
                                {
                                    if (particle != null && particle.Particle != null
                                        && particle.Particle.gameObject.name == "Effect Spark")
                                    {
                                        Flashes.Add((particle, particle.Distance));
                                    }
                                }
                            }
                        }
                    }

                    if (_effects == null)
                    {
                        return;
                    }

                    Plugin.Log.LogInfo(
                        $"Light of the game where bullets hit metal: {MetalEffects.Count} kinds found "
                        + $"in {listCount} lists, {Flashes.Count} white flashes");
                }

                bool switchOff = Plugin.On.Value && Visuals.MetalLightPercent.Value < 99.5f;

                if (switchOff == _switchedOff)
                {
                    return;
                }

                _switchedOff = switchOff;

                foreach (var effect in MetalEffects)
                {
                    effect.Light = !switchOff;
                }

                foreach (var flash in Flashes)
                {
                    // from where to where, in m, the game shows it
                    flash.It.Distance = switchOff ? new Vector2(1e9f, -1f) : flash.Own;
                }
            }
            catch (Exception error)
            {
                _broken = true;
                Plugin.Log.LogWarning($"The light on metal stays as in the game: {error}");
            }
        }
    }
}
