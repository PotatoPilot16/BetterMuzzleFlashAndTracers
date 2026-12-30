using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// Gives shadows to the light of the nearest tracers. Lamps and explosions are left to mods that take care of
    /// all light, such as TraceSix.
    /// </summary>
    internal static class Shadows
    {
        private static readonly List<Light> TracerLights = new List<Light>();
        private static float _nextSearch;
        private static bool _wasInRaid;

        /// <summary>Every frame, after the tracers are placed.</summary>
        internal static void Tick()
        {
            bool inRaid = Singleton<GameWorld>.Instantiated;

            if (inRaid != _wasInRaid)
            {
                _wasInRaid = inRaid;
                MetalLight.Restore();

                if (!inRaid)
                {
                    RemoveShadows();
                    TracerLights.Clear();
                    TracerGlow.RemoveLights();
                    TracerHit.RemoveAll();
                }
            }

            if (!inRaid)
            {
                return;
            }

            if (!Plugin.On.Value || !Plugin.TracerShadows.Value)
            {
                RemoveShadows();
                return;
            }

            if (Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + 2f;
                FindTracerLights();
            }

            int shadowCount = 0;
            int mostShadows = Plugin.MostTracerShadows.Value;

            // the nearest tracers come first
            for (int index = 0; index < TracerLights.Count; index++)
            {
                var light = TracerLights[index];

                if (light == null)
                {
                    TracerLights.Clear();
                    _nextSearch = 0f;
                    return;
                }

                if (!light.enabled)
                {
                    continue;
                }

                bool castShadows = shadowCount < mostShadows;

                if (castShadows)
                {
                    shadowCount++;
                }

                if (light.shadows != LightShadows.None == castShadows)
                {
                    continue;
                }

                if (!castShadows)
                {
                    light.shadows = LightShadows.None;
                    continue;
                }

                light.shadowBias = .05f;
                light.shadowNormalBias = .4f;
                light.shadowNearPlane = .2f;
                light.shadowCustomResolution = Plugin.ShadowPixels;
                light.shadowStrength = Plugin.TracerShadowStrength.Value * .01f;
                light.shadows = LightShadows.Soft;
            }
        }

        private static void FindTracerLights()
        {
            var root = GameObject.Find(TracerGlow.RootName);
            int childCount = root == null ? 0 : root.transform.childCount;

            if (childCount == TracerLights.Count && (childCount == 0 || TracerLights[0] != null))
            {
                return;
            }

            TracerLights.Clear();

            for (int index = 0; index < childCount; index++)
            {
                var light = root.transform.GetChild(index).GetComponent<Light>();

                if (light != null)
                {
                    TracerLights.Add(light);
                }
            }
        }

        /// <summary>Those that cast shadows in this picture.</summary>
        internal static void AddLitLights(List<Light> lights)
        {
            foreach (var light in TracerLights)
            {
                if (light != null && light.enabled && light.shadows != LightShadows.None)
                {
                    lights.Add(light);
                }
            }
        }

        internal static void RemoveShadows()
        {
            foreach (var light in TracerLights)
            {
                if (light != null && light.shadows != LightShadows.None)
                {
                    light.shadows = LightShadows.None;
                }
            }
        }
    }
}
