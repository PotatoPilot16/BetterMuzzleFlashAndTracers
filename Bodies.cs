using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace DynamicLights
{
    /// <summary>
    /// The same as Walls, for people and loose things. TraceSix 2.0.1 also takes the characters near the camera
    /// out of the shadows of the game, the player too, and looks at each of their parts again right before every
    /// picture. While one of our lights is lit, those within its reach get their shadow back, and the one step of
    /// TraceSix that takes it away waits. After that TraceSix takes them out again by itself. 1.1.0 leaves
    /// characters alone, there is nothing to do.
    /// </summary>
    internal static class Bodies
    {
        private static readonly List<Light> LitLights = new List<Light>();
        private static readonly List<(Vector3 At, float Far)> LitAreas = new List<(Vector3, float)>();
        private static FieldInfo _takenField;
        private static FieldInfo _partField;
        private static FieldInfo _originalModeField;
        private static FieldInfo _methodField;
        private static IDictionary _taken;
        private static bool _asked;
        private static bool _broken;
        private static bool _logged;

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_asked || !Others.TraceSix)
            {
                return;
            }

            _asked = true;

            try
            {
                var trackerType = AccessTools.TypeByName("TraceSix.Source.GiRtDynamic");

                if (trackerType == null)
                {
                    // TraceSix 1.1.0 does not have this type
                    return;
                }

                var entryType = AccessTools.Inner(trackerType, "Taken")
                    ?? throw new MissingMemberException("GiRtDynamic", "Taken");
                FieldInfo FindField(Type owner, string name) => AccessTools.Field(owner, name)
                    ?? throw new MissingFieldException(owner.Name, name);
                _takenField = FindField(trackerType, "_taken");
                _partField = FindField(entryType, "r");
                _originalModeField = FindField(entryType, "was");
                _methodField = FindField(entryType, "how");
                _taken = _takenField.GetValue(null) as IDictionary
                    ?? throw new InvalidCastException("GiRtDynamic has another list");
                new Harmony(Plugin.Guid + ".tracesix").Patch(
                    AccessTools.DeclaredMethod(trackerType, "Apply", new[] { entryType })
                    ?? throw new MissingMethodException("GiRtDynamic.Apply"),
                    prefix: new HarmonyMethod(typeof(Bodies), nameof(AllowTakeOut)));
                Game.BeforePicture(BeforePicture);
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>After everything has moved, before the camera looks for what casts shadows.</summary>
        private static void BeforePicture()
        {
            LitAreas.Clear();

            if (_broken || !Plugin.On.Value || !Plugin.TraceSixWalls.Value)
            {
                return;
            }

            try
            {
                LitLights.Clear();
                MuzzleGlow.AddLitLights(LitLights);
                Shadows.AddLitLights(LitLights);

                if (LitLights.Count == 0)
                {
                    return;
                }

                foreach (var light in LitLights)
                {
                    LitAreas.Add((light.transform.position, light.range * light.range));
                }

                if (_taken.Count == 0)
                {
                    return;
                }

                int shadowCount = 0;

                foreach (var entry in _taken.Values)
                {
                    var renderer = _partField.GetValue(entry) as Renderer;

                    if (renderer == null || GunShadow.IsHidden(renderer) || !IsNearLight(renderer))
                    {
                        continue;
                    }

                    int method = (byte)_methodField.GetValue(entry);

                    // a model that is only there for its shadow, such as the player's own body
                    if (method == 2)
                    {
                        if (renderer.forceRenderingOff)
                        {
                            renderer.forceRenderingOff = false;
                        }

                        shadowCount++;
                    }
                    else if (method == 1)
                    {
                        var originalMode = (ShadowCastingMode)_originalModeField.GetValue(entry);

                        if (renderer.shadowCastingMode != originalMode)
                        {
                            renderer.shadowCastingMode = originalMode;
                        }

                        shadowCount++;
                    }
                }

                if (!_logged && shadowCount > 0)
                {
                    _logged = true;
                    Plugin.Log.LogInfo(
                        $"TraceSix: {shadowCount} of {_taken.Count} parts of people and things "
                        + $"cast shadows for {LitLights.Count} of our lights");
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>
        /// Before TraceSix takes one part out. False: not while our light shines on it, it asks again for the
        /// next picture.
        /// </summary>
        public static bool AllowTakeOut(object __0)
        {
            if (_broken || LitAreas.Count == 0)
            {
                return true;
            }

            try
            {
                var renderer = _partField.GetValue(__0) as Renderer;
                return renderer == null || !IsNearLight(renderer);
            }
            catch (Exception error)
            {
                Failed(error);
                return true;
            }
        }

        private static bool IsNearLight(Renderer renderer)
        {
            var bounds = renderer.bounds;

            foreach (var(position, reachSquared)in LitAreas)
            {
                if (bounds.SqrDistance(position) <= reachSquared)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// From now on TraceSix does as it likes: it takes everything out again before the next picture.
        /// </summary>
        private static void Failed(Exception error)
        {
            if (_broken)
            {
                return;
            }

            _broken = true;
            LitAreas.Clear();
            Plugin.Log.LogWarning(
                "TraceSix: people throw no shadow in the light of flashes and tracers "
                + $"while its ray tracing is on: {error}");
        }
    }
}
