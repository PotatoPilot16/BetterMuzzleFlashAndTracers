using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>Gives shadows to the light of the nearest tracers. Lamps and explosions are left to mods that take care of all light, such as TraceSix.</summary>
    internal static class Shadows
    {
        private static readonly List<Light> Streaks = new List<Light>(); private static float _next; private static bool _raid;

        /// <summary>Every frame, after the tracers are placed.</summary>
        internal static void Tick()
        {
            bool raid = Singleton<GameWorld>.Instantiated; if (raid != _raid) { _raid = raid; MetalLight.Again(); if (!raid) { Leave(); Streaks.Clear(); TracerGlow.Drop(); TracerHit.Drop(); } }
            if (!raid) return; if (!Plugin.On.Value || !Plugin.Tracers.Value) { Leave(); return; }
            if (Time.unscaledTime >= _next) { _next = Time.unscaledTime + 2f; Group(); }
            int n = 0, most = Plugin.MostTracers.Value; for (int i = 0; i < Streaks.Count; i++) // the nearest tracers come first
            {
                var l = Streaks[i]; if (l == null) { Streaks.Clear(); _next = 0f; return; } if (!l.enabled) continue; bool on = n < most; if (on) n++; if (l.shadows != LightShadows.None == on) continue; if (!on) { l.shadows = LightShadows.None; continue; }
                l.shadowBias = .05f; l.shadowNormalBias = .4f; l.shadowNearPlane = .2f; l.shadowCustomResolution = Plugin.Pixels; l.shadowStrength = Plugin.Dark.Value * .01f; l.shadows = LightShadows.Soft;
            }
        }

        private static void Group()
        {
            var g = GameObject.Find(TracerGlow.Root); int n = g == null ? 0 : g.transform.childCount; if (n == Streaks.Count && (n == 0 || Streaks[0] != null)) return;
            Streaks.Clear(); for (int i = 0; i < n; i++) { var l = g.transform.GetChild(i).GetComponent<Light>(); if (l != null) Streaks.Add(l); }
        }

        /// <summary>Those that cast shadows in this picture.</summary>
        internal static void Shining(List<Light> to) { foreach (var l in Streaks) if (l != null && l.enabled && l.shadows != LightShadows.None) to.Add(l); }

        internal static void Leave() { foreach (var l in Streaks) if (l != null && l.shadows != LightShadows.None) l.shadows = LightShadows.None; }
    }
}