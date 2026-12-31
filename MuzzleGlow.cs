using System;
using System.Collections.Generic;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The game gives each gun a light that shines 6 to 12 m in all directions, without shadows, so it goes
    /// through everything. Here it gets shadows (for the nearest guns only, six pictures of the surroundings
    /// each), or becomes a short cone from the muzzle back to the shooter. The game still switches it, so it
    /// follows each gun's own flash, and a gun without a flash stays dark.
    /// </summary>
    internal static class MuzzleGlow
    {
        private sealed class GunLight
        {
            public MuzzleLight Source;
            public Light Lamp;
            public LightType Type;
            public Vector2 Range;
            public float Angle;
            public float InnerAngle;
            public Quaternion Rotation;
            public AnimationCurve Curve;
            public AnimationCurve ScaledCurve;
            public float ScaledTimes = -1f;
            public Transform Muzzle;
            public bool HasShadows;
            public float Distance;
            public float ShadowBias;
            public float ShadowNormalBias;
            public float ShadowNearPlane;
            public float ShadowStrength;
            public LightShadows Shadows;
            public int ShadowResolution;
        }

        private static readonly List<GunLight> GunLights = new List<GunLight>();
        private static readonly Dictionary<Key, (AnimationCurve Curve, Vector2 Range)> ScaledCurves =
            new Dictionary<Key, (AnimationCurve, Vector2)>();
        private static (FlashLight, float, float, float, float, int, float) _lastSettings;
        private static float _nextPick;
        private static bool _shadowsLogged;
        private static readonly List<GunLight> NearGuns = new List<GunLight>();

        private static readonly Comparison<GunLight> ByDistance = (first, second) =>
            first.Distance.CompareTo(second.Distance);
        private static int _errors;
        private static int _loggedGuns;

        internal static void ApplyToAll()
        {
            foreach (GunLight gunLight in GunLights)
            {
                if (gunLight.Source != null && gunLight.Lamp != null)
                {
                    try
                    {
                        ApplySettings(gunLight);
                    }
                    catch (Exception error)
                    {
                        Failed(error);
                    }
                }
            }

            _nextPick = 0f;
        }

        /// <summary>The light of a gun is there: once for each gun.</summary>
        public static void AfterLightStarted(MuzzleLight __instance)
        {
            try
            {
                if (__instance == null || __instance.Lights is not { Length: > 0 } lamps || lamps[0] == null)
                {
                    return;
                }

                GunLight gunLight = new GunLight
                {
                    Source = __instance,
                    Lamp = lamps[0],
                    Range = __instance.Range,
                    Curve = __instance.LightIntensityCurve
                };

                // a copy of a gun that was changed already
                if (gunLight.Curve != null && ScaledCurves.TryGetValue(Key.Of(gunLight.Curve), out var original))
                {
                    gunLight.Curve = original.Curve;
                    gunLight.Range = original.Range;
                }

                gunLight.Type = gunLight.Lamp.type;
                gunLight.Angle = gunLight.Lamp.spotAngle;
                gunLight.InnerAngle = gunLight.Lamp.innerSpotAngle;
                gunLight.Rotation = gunLight.Lamp.transform.localRotation;
                gunLight.Shadows = gunLight.Lamp.shadows;
                gunLight.ShadowBias = gunLight.Lamp.shadowBias;
                gunLight.ShadowNormalBias = gunLight.Lamp.shadowNormalBias;
                gunLight.ShadowNearPlane = gunLight.Lamp.shadowNearPlane;
                gunLight.ShadowStrength = gunLight.Lamp.shadowStrength;
                gunLight.ShadowResolution = gunLight.Lamp.shadowCustomResolution;
                gunLight.Muzzle = FindMuzzle(gunLight.Lamp.transform);
                GunLights.Add(gunLight);
                ApplySettings(gunLight);
                _nextPick = 0f;

                if (_loggedGuns++ < 3)
                {
                    LogGunLight(gunLight);
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        private static void LogGunLight(GunLight gunLight)
        {
            string gunName = gunLight.Lamp.transform.root.name;
            string muzzle = "not found, short light in all directions";

            if (gunLight.Muzzle != null)
            {
                float distance = (gunLight.Muzzle.position - gunLight.Lamp.transform.position).magnitude;
                muzzle = FormattableString.Invariant($"{distance:0.00} m away");
            }

            Plugin.Log.LogDebug(
                FormattableString.Invariant($"Muzzle flash light on {gunName}: ")
                + FormattableString.Invariant($"range {gunLight.Range.x:0.0} to {gunLight.Range.y:0.0} m, ")
                + FormattableString.Invariant($"{gunLight.Type}, muzzle {muzzle}"));
        }

        /// <summary>The muzzle hangs beside the light, or somewhere under the same gun.</summary>
        private static Transform FindMuzzle(Transform lamp)
        {
            for (var parent = lamp.parent; parent != null; parent = parent.parent)
            {
                var found = FindMuzzleBelow(parent, 4);

                if (found != null)
                {
                    return found;
                }

                if (parent.GetComponent<MuzzleManager>() != null)
                {
                    break;
                }
            }

            return null;
        }

        private static Transform FindMuzzleBelow(Transform parent, int depth)
        {
            for (int index = 0; index < parent.childCount; index++)
            {
                var child = parent.GetChild(index);

                if (child.name == "fireport")
                {
                    return child;
                }
            }

            if (depth > 0)
            {
                for (int index = 0; index < parent.childCount; index++)
                {
                    if (FindMuzzleBelow(parent.GetChild(index), depth - 1) is { } found)
                    {
                        return found;
                    }
                }
            }

            return null;
        }

        /// <summary>When a setting changes, all lights follow at once.</summary>
        internal static void Tick()
        {
            var settings = (Plugin.ActiveFlashKind, Plugin.ShooterReach.Value, Plugin.ShooterAngle.Value,
                Plugin.ShooterBrightness.Value, Plugin.FlashShadowStrength.Value, Plugin.ShadowPixels,
                Plugin.FlashShadowStart.Value);

            if (settings == _lastSettings)
            {
                if (settings.Item1 == FlashLight.WithShadows && Time.unscaledTime >= _nextPick)
                {
                    _nextPick = Time.unscaledTime + .25f;

                    try
                    {
                        PickNearestGuns();
                    }
                    catch (Exception error)
                    {
                        Failed(error);
                    }
                }

                return;
            }

            _lastSettings = settings;
            _nextPick = 0f;

            for (int index = GunLights.Count - 1; index >= 0; index--)
            {
                GunLight gunLight = GunLights[index];

                if (gunLight.Source == null || gunLight.Lamp == null)
                {
                    if (gunLight.ScaledCurve != null)
                    {
                        ScaledCurves.Remove(Key.Of(gunLight.ScaledCurve));
                    }

                    GunShadow.Forget(gunLight.Source);
                    GunLights.RemoveAt(index);
                    continue;
                }

                try
                {
                    ApplySettings(gunLight);
                }
                catch (Exception error)
                {
                    Failed(error);
                }
            }
        }

        /// <summary>
        /// Shadows for the nearest guns, four times a second and not at the shot: the game switches the light on
        /// whenever it likes.
        /// </summary>
        private static void PickNearestGuns()
        {
            var camera = Camera.main;

            if (camera == null)
            {
                return;
            }

            var eye = camera.transform.position;
            float range = Plugin.FlashShadowRange.Value;
            NearGuns.Clear();

            for (int index = GunLights.Count - 1; index >= 0; index--)
            {
                GunLight gunLight = GunLights[index];

                if (gunLight.Source == null || gunLight.Lamp == null)
                {
                    if (gunLight.ScaledCurve != null)
                    {
                        ScaledCurves.Remove(Key.Of(gunLight.ScaledCurve));
                    }

                    GunShadow.Forget(gunLight.Source);
                    GunLights.RemoveAt(index);
                    continue;
                }

                gunLight.Distance = (gunLight.Lamp.transform.position - eye).magnitude;

                if (gunLight.Distance <= range && gunLight.Lamp.gameObject.activeInHierarchy)
                {
                    NearGuns.Add(gunLight);
                }
                else
                {
                    SetShadows(gunLight, false);
                }
            }

            if (NearGuns.Count > 1)
            {
                NearGuns.Sort(ByDistance);
            }

            int mostShadows = Plugin.MostFlashShadows.Value;

            for (int index = 0; index < NearGuns.Count; index++)
            {
                SetShadows(NearGuns[index], index < mostShadows);
            }
        }

        private static bool _hooked;

        internal static void Hook()
        {
            if (_hooked)
            {
                return;
            }

            _hooked = true;
            Game.BeforePicture(KeepWallsDark);
        }

        // m, the earliest start of the shadows, with a wall right beside the muzzle
        private const float StartNearWall = .15f;
        private const float StartStep = .05f;

        // the start is a cube around the light, and this is how far its corners reach
        private const float CubeCorner = 1.75f;

        /// <summary>
        /// Right before every picture, when the guns are in place. Shadows start late enough to leave out the gun
        /// itself. A wall that is closer than that would be left out too, and the light would shine into the next
        /// room. So beside a wall they start just before it. Parts of the gun this close are always taken out.
        /// </summary>
        private static void KeepWallsDark()
        {
            if (Plugin.ActiveFlashKind != FlashLight.WithShadows)
            {
                return;
            }

            float usualStart = Plugin.FlashShadowStart.Value;

            try
            {
                foreach (GunLight gunLight in NearGuns)
                {
                    if (!gunLight.HasShadows || gunLight.Lamp == null || !gunLight.Lamp.isActiveAndEnabled)
                    {
                        continue;
                    }

                    float start = StartBeforeWall(gunLight.Lamp.transform.position, usualStart);

                    if (gunLight.Lamp.intensity > .01f)
                    {
                        GunShadow.Hide(gunLight.Source, gunLight.Lamp.transform.position, usualStart);
                    }

                    if (gunLight.Lamp.shadowNearPlane != start)
                    {
                        gunLight.Lamp.shadowNearPlane = start;
                    }
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>The latest start of the shadows at which no wall is left out.</summary>
        private static float StartBeforeWall(Vector3 position, float usualStart)
        {
            float start = usualStart;

            while (start > StartNearWall && Physics.CheckSphere(position, start * CubeCorner, TracerGlow.SolidLayers,
                QueryTriggerInteraction.Ignore))
            {
                start -= StartStep;
            }

            return Mathf.Max(start, Mathf.Min(usualStart, StartNearWall));
        }

        /// <summary>Every frame: does a gun fire further away than the game draws shadows?</summary>
        internal static void ExtendShadowDistance()
        {
            if (Plugin.ActiveFlashKind != FlashLight.WithShadows || NearGuns.Count == 0 || Others.TraceSix)
            {
                // the limit belongs to all shadows, and that mod is in charge of them
                return;
            }

            float limit = Reach.GameDistance * .85f;

            // the furthest first
            for (int index = NearGuns.Count - 1; index >= 0; index--)
            {
                GunLight gunLight = NearGuns[index];
                float distance = gunLight.Distance + 12f;

                if (distance <= limit)
                {
                    return;
                }

                if (gunLight.HasShadows && gunLight.Lamp != null && gunLight.Lamp.enabled)
                {
                    Reach.Request(distance);
                }
            }
        }

        /// <summary>Guns that fire right now, with shadows.</summary>
        internal static void AddLitLights(List<Light> lights)
        {
            if (Plugin.ActiveFlashKind == FlashLight.WithShadows)
            {
                foreach (GunLight gunLight in NearGuns)
                {
                    if (gunLight.HasShadows && gunLight.Lamp != null && gunLight.Lamp.isActiveAndEnabled
                        && gunLight.Lamp.intensity > .01f)
                    {
                        lights.Add(gunLight.Lamp);
                    }
                }
            }
        }

        private static void SetShadows(GunLight gunLight, bool enable)
        {
            var light = gunLight.Lamp;

            if (gunLight.HasShadows == enable)
            {
                if (enable && light.shadows == LightShadows.None)
                {
                    light.shadows = LightShadows.Soft;
                }

                return;
            }

            // another mod may have taken them away
            gunLight.HasShadows = enable;

            if (!enable)
            {
                light.shadows = gunLight.Shadows;
                light.shadowBias = gunLight.ShadowBias;
                light.shadowNormalBias = gunLight.ShadowNormalBias;
                light.shadowNearPlane = gunLight.ShadowNearPlane;
                light.shadowStrength = gunLight.ShadowStrength;
                light.shadowCustomResolution = gunLight.ShadowResolution;
                return;
            }

            light.shadowStrength = Plugin.FlashShadowStrength.Value * .01f;
            light.shadowCustomResolution = Plugin.ShadowPixels;
            light.shadowNearPlane = Plugin.FlashShadowStart.Value;
            light.shadowBias = .05f;
            light.shadowNormalBias = .4f;
            light.shadows = LightShadows.Soft;

            if (!_shadowsLogged)
            {
                _shadowsLogged = true;
                Plugin.Log.LogDebug(
                    $"Muzzle flash light with shadows, first on {light.transform.root.name}: "
                    + FormattableString.Invariant($"{light.type}, mode {light.renderMode}, ")
                    + FormattableString.Invariant($"game shadows {QualitySettings.shadows} ")
                    + FormattableString.Invariant($"up to {QualitySettings.shadowDistance:0} m"));
            }
        }

        private static void ApplySettings(GunLight gunLight)
        {
            var lamp = gunLight.Lamp;
            SetShadows(gunLight, false);

            if (Plugin.ActiveFlashKind != FlashLight.OnlyTheShooter)
            {
                lamp.type = gunLight.Type;
                lamp.spotAngle = gunLight.Angle;
                lamp.innerSpotAngle = gunLight.InnerAngle;
                lamp.transform.localRotation = gunLight.Rotation;
                gunLight.Source.Range = gunLight.Range;
                lamp.range = Mathf.Max(gunLight.Range.x, gunLight.Range.y);

                if (gunLight.Curve != null)
                {
                    gunLight.Source.LightIntensityCurve = gunLight.Curve;
                }

                return;
            }

            float reach = Plugin.ShooterReach.Value;
            float brightness = Plugin.ShooterBrightness.Value;
            gunLight.Source.Range = new Vector2(reach, reach);
            lamp.range = reach;

            if (gunLight.Muzzle != null)
            {
                lamp.type = LightType.Spot;
                lamp.spotAngle = Plugin.ShooterAngle.Value;
                lamp.innerSpotAngle = lamp.spotAngle * .5f;

                // bullets leave downwards in the terms of this piece, so the shooter is upwards
                lamp.transform.rotation = Quaternion.LookRotation(gunLight.Muzzle.up, gunLight.Muzzle.forward);
            }

            if (gunLight.Curve == null)
            {
                return;
            }

            if (gunLight.ScaledTimes != brightness)
            {
                if (gunLight.ScaledCurve != null)
                {
                    ScaledCurves.Remove(Key.Of(gunLight.ScaledCurve));
                }

                var scaledCurve = new AnimationCurve();

                foreach (var gameKey in gunLight.Curve.keys)
                {
                    var key = gameKey;
                    key.value *= brightness;
                    key.inTangent *= brightness;
                    key.outTangent *= brightness;
                    scaledCurve.AddKey(key);
                }

                scaledCurve.preWrapMode = gunLight.Curve.preWrapMode;
                scaledCurve.postWrapMode = gunLight.Curve.postWrapMode;
                gunLight.ScaledCurve = scaledCurve;
                gunLight.ScaledTimes = brightness;
                ScaledCurves[Key.Of(scaledCurve)] = (gunLight.Curve, gunLight.Range);
            }

            gunLight.Source.LightIntensityCurve = gunLight.ScaledCurve;
        }

        private static void Failed(Exception error)
        {
            if (++_errors <= 3)
            {
                Plugin.Log.LogError($"Muzzle flash light: {error}");
            }
        }
    }
}
