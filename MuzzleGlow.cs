using System;
using System.Collections.Generic;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The game gives each gun a light that shines 6 to 12 m in all directions, without shadows, so it goes through everything. Here it gets shadows (for the nearest guns only, six
    /// pictures of the surroundings each), or becomes a short cone from the muzzle back to the shooter. The game still switches it, so it follows each gun's own flash, and a gun without a flash stays dark.
    /// </summary>
    internal static class MuzzleGlow
    {
        private sealed class Known { public MuzzleLight It; public Light Lamp; public LightType Type; public Vector2 Range; public float Angle, Inner; public Quaternion Turn; public AnimationCurve Curve, Own; public float OwnTimes = -1f; public Transform Port; public bool Dark; public float Far, Bias, Normal, Near, Strength; public LightShadows Shadows; public int Sharp; }

        private static readonly List<Known> All = new List<Known>(); private static readonly Dictionary<Key, (AnimationCurve Curve, Vector2 Range)> Ours = new Dictionary<Key, (AnimationCurve, Vector2)>();
        private static (FlashLight, float, float, float, float, int, float) _last; private static float _nextNear; private static bool _shown; private static readonly List<Known> Near = new List<Known>(); private static readonly Comparison<Known> Nearest = (a, b) => a.Far.CompareTo(b.Far); private static int _errors, _told;

        internal static void Off() { foreach (var k in All) if (k.It != null && k.Lamp != null) try { Set(k); } catch (Exception e) { Failed(e); } _nextNear = 0f; }

        /// <summary>The light of a gun is there: once for each gun.</summary>
        public static void Born(MuzzleLight __instance)
        {
            try
            {
                if (__instance == null || __instance.Lights is not { Length: > 0 } lamps || lamps[0] == null) return;
                var k = new Known { It = __instance, Lamp = lamps[0], Range = __instance.Range, Curve = __instance.LightIntensityCurve };
                if (k.Curve != null && Ours.TryGetValue(Key.Of(k.Curve), out var first)) { k.Curve = first.Curve; k.Range = first.Range; } // a copy of a gun that was changed already
                k.Type = k.Lamp.type; k.Angle = k.Lamp.spotAngle; k.Inner = k.Lamp.innerSpotAngle; k.Turn = k.Lamp.transform.localRotation; k.Shadows = k.Lamp.shadows; k.Bias = k.Lamp.shadowBias; k.Normal = k.Lamp.shadowNormalBias; k.Near = k.Lamp.shadowNearPlane; k.Strength = k.Lamp.shadowStrength; k.Sharp = k.Lamp.shadowCustomResolution;
                k.Port = Port(k.Lamp.transform); All.Add(k); Set(k); _nextNear = 0f;
                if (_told++ < 3) Plugin.Log.LogDebug(FormattableString.Invariant($"Muzzle flash light on {k.Lamp.transform.root.name}: range {k.Range.x:0.0} to {k.Range.y:0.0} m, {k.Type}, muzzle {(k.Port == null ? "not found, short light in all directions" : (k.Port.position - k.Lamp.transform.position).magnitude.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m away")}"));
            }
            catch (Exception e) { Failed(e); }
        }

        /// <summary>Hangs beside the light, or somewhere under the same gun.</summary>
        private static Transform Port(Transform lamp)
        {
            for (var up = lamp.parent; up != null; up = up.parent)
            {
                var found = Below(up, 4); if (found != null) return found;
                if (up.GetComponent<MuzzleManager>() != null) break;
            }
            return null;
        }

        private static Transform Below(Transform t, int deep)
        {
            for (int i = 0; i < t.childCount; i++) { var c = t.GetChild(i); if (c.name == "fireport") return c; }
            if (deep > 0) for (int i = 0; i < t.childCount; i++) if (Below(t.GetChild(i), deep - 1) is { } found) return found;
            return null;
        }

        /// <summary>When a setting changes, all lights follow at once.</summary>
        internal static void Tick()
        {
            var now = (Plugin.Kind, Plugin.ShooterReach.Value, Plugin.ShooterAngle.Value, Plugin.ShooterBright.Value, Plugin.ShadowDark.Value, Plugin.Pixels, Plugin.ShadowNear.Value);
            if (now == _last) { if (now.Item1 == FlashLight.WithShadows && Time.unscaledTime >= _nextNear) { _nextNear = Time.unscaledTime + .25f; try { Pick(); } catch (Exception e) { Failed(e); } } return; }
            _last = now; _nextNear = 0f;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var k = All[i]; if (k.It == null || k.Lamp == null) { if (k.Own != null) Ours.Remove(Key.Of(k.Own)); All.RemoveAt(i); continue; }
                try { Set(k); } catch (Exception e) { Failed(e); }
            }
        }

        /// <summary>Shadows for the nearest guns, four times a second and not at the shot: the game switches the light on whenever it likes.</summary>
        private static void Pick()
        {
            var camera = Camera.main; if (camera == null) return; var eye = camera.transform.position; float within = Plugin.ShadowWithin.Value; Near.Clear();
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var k = All[i]; if (k.It == null || k.Lamp == null) { if (k.Own != null) Ours.Remove(Key.Of(k.Own)); All.RemoveAt(i); continue; }
                k.Far = (k.Lamp.transform.position - eye).magnitude; if (k.Far <= within && k.Lamp.gameObject.activeInHierarchy) Near.Add(k); else Shade(k, false);
            }
            if (Near.Count > 1) Near.Sort(Nearest); int most = Plugin.ShadowMost.Value; for (int i = 0; i < Near.Count; i++) Shade(Near[i], i < most);
        }

        /// <summary>Every frame: does a gun fire further away than the game draws shadows?</summary>
        internal static void Far()
        {
            if (Plugin.Kind != FlashLight.WithShadows || Near.Count == 0 || Others.TraceSix) return; // the limit belongs to all shadows, and that mod is in charge of them
            float limit = Reach.Game * .85f;
            for (int i = Near.Count - 1; i >= 0; i--) { var k = Near[i]; float far = k.Far + 12f; if (far <= limit) return; if (k.Dark && k.Lamp != null && k.Lamp.enabled) { Reach.Need(far); } } // the furthest first
        }

        /// <summary>Guns that fire right now, with shadows.</summary>
        internal static void Shining(List<Light> to) { if (Plugin.Kind == FlashLight.WithShadows) foreach (var k in Near) if (k.Dark && k.Lamp != null && k.Lamp.isActiveAndEnabled && k.Lamp.intensity > .01f) to.Add(k.Lamp); }

        private static void Shade(Known k, bool on)
        {
            var l = k.Lamp; if (k.Dark == on) { if (on && l.shadows == LightShadows.None) l.shadows = LightShadows.Soft; return; } k.Dark = on; // another mod may have taken them away
            if (!on) { l.shadows = k.Shadows; l.shadowBias = k.Bias; l.shadowNormalBias = k.Normal; l.shadowNearPlane = k.Near; l.shadowStrength = k.Strength; l.shadowCustomResolution = k.Sharp; return; }
            l.shadowStrength = Plugin.ShadowDark.Value * .01f; l.shadowCustomResolution = Plugin.Pixels; l.shadowNearPlane = Plugin.ShadowNear.Value; l.shadowBias = .05f; l.shadowNormalBias = .4f; l.shadows = LightShadows.Soft;
            if (!_shown) { _shown = true; Plugin.Log.LogDebug(FormattableString.Invariant($"Muzzle flash light with shadows, first on {l.transform.root.name}: {l.type}, mode {l.renderMode}, game shadows {QualitySettings.shadows} up to {QualitySettings.shadowDistance:0} m")); }
        }

        private static void Set(Known k)
        {
            var lamp = k.Lamp; Shade(k, false);
            if (Plugin.Kind != FlashLight.OnlyTheShooter)
            {
                lamp.type = k.Type; lamp.spotAngle = k.Angle; lamp.innerSpotAngle = k.Inner; lamp.transform.localRotation = k.Turn; k.It.Range = k.Range; lamp.range = Mathf.Max(k.Range.x, k.Range.y); if (k.Curve != null) k.It.LightIntensityCurve = k.Curve; return;
            }
            float reach = Plugin.ShooterReach.Value, times = Plugin.ShooterBright.Value; k.It.Range = new Vector2(reach, reach); lamp.range = reach;
            if (k.Port != null)
            {
                lamp.type = LightType.Spot; lamp.spotAngle = Plugin.ShooterAngle.Value; lamp.innerSpotAngle = lamp.spotAngle * .5f;
                lamp.transform.rotation = Quaternion.LookRotation(k.Port.up, k.Port.forward); // bullets leave downwards in the terms of this piece, so the shooter is upwards
            }
            if (k.Curve == null) return;
            if (k.OwnTimes != times)
            {
                if (k.Own != null) Ours.Remove(Key.Of(k.Own));
                var own = new AnimationCurve(); foreach (var old in k.Curve.keys) { var key = old; key.value *= times; key.inTangent *= times; key.outTangent *= times; own.AddKey(key); }
                own.preWrapMode = k.Curve.preWrapMode; own.postWrapMode = k.Curve.postWrapMode; k.Own = own; k.OwnTimes = times; Ours[Key.Of(own)] = (k.Curve, k.Range);
            }
            k.It.LightIntensityCurve = k.Own;
        }

        private static void Failed(Exception e) { if (++_errors <= 3) Plugin.Log.LogError($"Muzzle flash light: {e}"); }
    }
}
