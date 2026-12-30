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
    /// Where a bullet hits metal, the game shows a white flash, a picture 30 to 80 cm wide, more than twice as bright as white. The glow of the camera makes a round spot of it that hides the
    /// sparks. It is left out here, only on metal, and the sparks and their small burst stay. The light 5 cm in front of the metal is off too, and TracerHit has one instead that only shines
    /// away from it. At 100 percent everything stays as in the game.
    /// </summary>
    internal static class MetalLight
    {
        private static readonly List<Effects.Effect> Metals = new List<Effects.Effect>(); private static readonly List<(Effects.Effect.ParticleSys It, Vector2 Own)> Flashes = new List<(Effects.Effect.ParticleSys, Vector2)>(); private static Effects _effects; private static float _search; private static bool _broken, _off;

        /// <summary>The intensity for this share of the light: the game counts intensity like a color on the screen, half the number is about a fifth of the light.</summary>
        internal static float Share(float percent) => Mathf.Pow(Mathf.Clamp01(percent * .01f), 1f / 2.2f);
        internal static bool Is(MaterialType m) => m == MaterialType.MetalThin || m == MaterialType.MetalThick || m == MaterialType.MetalNoDecal || m == MaterialType.GarbageMetal || m == MaterialType.Grate;

        /// <summary>The light of the game on metal is off, ours has to do it.</summary>
        internal static bool Replaced => _off && Metals.Count > 0;

        /// <summary>A raid begins or ends: the game has another list then.</summary>
        internal static void Again() { try { if (_off) foreach (var e in Metals) if (e != null) e.Light = true; if (_off) foreach (var f in Flashes) f.It.Distance = f.Own; } catch (Exception) { } Metals.Clear(); Flashes.Clear(); _off = false; _effects = null; _search = 0f; }

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_broken) return;
            try
            {
                if (_effects == null)
                {
                    Metals.Clear(); Flashes.Clear(); _off = false; if (Time.unscaledTime < _search) return; _search = Time.unscaledTime + 2f; int lists = 0;
                    foreach (var all in UnityEngine.Object.FindObjectsByType<Effects>(FindObjectsInactive.Include, FindObjectsSortMode.None)) // every one there is, not just the first
                    {
                        if (all == null || all.EffectsArray == null) continue; lists++; if (_effects == null || all.isActiveAndEnabled) _effects = all;
                        foreach (var e in all.EffectsArray)
                        {
                            if (e == null || !e.Light || e.LightRange > 4f || e.MaterialTypes == null) continue; bool metal = false; foreach (var m in e.MaterialTypes) metal |= Is(m); if (!metal) continue; Metals.Add(e); // a larger one is an explosion
                            if (e.Particles != null) foreach (var p in e.Particles) if (p != null && p.Particle != null && p.Particle.gameObject.name == "Effect Spark") Flashes.Add((p, p.Distance));
                        }
                    }
                    if (_effects == null) return; Plugin.Log.LogInfo($"Light of the game where bullets hit metal: {Metals.Count} kinds found in {lists} lists, {Flashes.Count} white flashes");
                }
                bool off = Plugin.On.Value && Visuals.Metal.Value < 99.5f; if (off == _off) return; _off = off; foreach (var e in Metals) e.Light = !off; foreach (var f in Flashes) f.It.Distance = off ? new Vector2(1e9f, -1f) : f.Own; // from where to where, in m, the game shows it
            }
            catch (Exception e) { _broken = true; Plugin.Log.LogWarning($"The light on metal stays as in the game: {e}"); }
        }
    }
}