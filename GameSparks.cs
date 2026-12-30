using System;
using System.Collections.Generic;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The game's own sparks, those of a bullet on metal, in the color of the tracer: a copy of the game's spark object with another tint, fed with the numbers of the game (speed, drag, wobble, thickness).
    /// The flash is the game's own too. Everything comes from the running game, nothing of it is in this mod. The original objects stay as they are.
    /// </summary>
    internal static class GameSparks
    {
        private const string Copy = "Dynamic tracer sparks"; private const int Kept = 8;
        private static readonly int Tint = Shader.PropertyToID("_TintColor");
        private static readonly List<(SimpleSparksRenderer Sparks, Material Paint, Color Color)> Copies = new List<(SimpleSparksRenderer, Material, Color)>();
        private static SimpleSparksAdapter _from; private static ParticleSystemAdapter _flash, _burst; private static float _search, _top; private static int _next; private static bool _broken;

        /// <summary>Something went wrong with the game's objects: ours from now on.</summary>
        internal static void Broken(Exception e) { _broken = true; Plugin.Log.LogWarning($"The game's sparks do not work, tracer hits get ours: {e}"); }

        /// <summary>False: the game has no such sparks at the moment, then ours are drawn.</summary>
        internal static bool Ready()
        {
            if (_broken) return false; if (_from != null && _from.SimpleSparksObject != null) return true; if (Time.unscaledTime < _search) return false; _search = Time.unscaledTime + 5f;
            Copies.Clear(); _next = 0; _from = null; _flash = _burst = null;
            foreach (var a in UnityEngine.Object.FindObjectsByType<SimpleSparksAdapter>(FindObjectsSortMode.None)) if (a != null && a.gameObject.name == "SimpleSparksRenderer" && a.SimpleSparksObject != null) { _from = a; break; }
            if (_from == null) { Plugin.Log.LogDebug("The game's sparks were not found, tracer hits get ours."); return false; }
            foreach (var a in UnityEngine.Object.FindObjectsByType<ParticleSystemAdapter>(FindObjectsSortMode.None)) { if (a == null) continue; string name = a.gameObject.name; if (name == "Effect Spark" && _flash == null) _flash = a; else if (name == "Effect Sparks" && _burst == null) _burst = a; }
            foreach (var c in new[] { _from.LifetimeCurve, _from.SpeedCurve, _from.GravityCurve, _from.DragCurve }) if (c.Values == null || c.Values.Length < 128) throw new InvalidOperationException("curve without values");
            foreach (var c in new[] { _from.EmissionCurve, _from.SizeCurve, _from.TurbulenceAmplitudeCurve, _from.TurbulenceFrequencyCurve }) if (c.Values == null || c.Values.Length < 128) throw new InvalidOperationException("byte curve without values");
            var paint = _from.SimpleSparksObject.GetComponent<MeshRenderer>()?.sharedMaterial; _top = paint != null && paint.HasProperty(Tint) ? paint.GetColor(Tint).maxColorComponent : 2f;
            Plugin.Log.LogDebug($"The game's sparks found, tint {_top:0.##}, flash {_flash != null}, {_burst != null}"); return true;
        }

        /// <summary>color: brightest part 1. One copy for each color, the oldest is painted over when there are too many.</summary>
        private static SimpleSparksRenderer Of(Color color)
        {
            for (int i = Copies.Count - 1; i >= 0; i--)
            {
                var c = Copies[i]; if (c.Sparks == null || c.Paint == null) { Copies.RemoveAt(i); continue; }
                if (Mathf.Abs(c.Color.r - color.r) + Mathf.Abs(c.Color.g - color.g) + Mathf.Abs(c.Color.b - color.b) < .03f) return c.Sparks;
            }
            (SimpleSparksRenderer Sparks, Material Paint, Color Color) one;
            if (Copies.Count >= Kept) { _next %= Copies.Count; one = Copies[_next]; one.Color = color; Copies[_next++] = one; }
            else
            {
                var from = _from.SimpleSparksObject.transform; var g = UnityEngine.Object.Instantiate(from.gameObject, from.parent); g.name = Copy; g.transform.SetPositionAndRotation(from.position, from.rotation);
                for (int i = g.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(g.transform.GetChild(i).gameObject); // only the sparks themselves
                var skin = g.GetComponent<MeshRenderer>(); one = (g.GetComponent<SimpleSparksRenderer>(), skin.material, color); Copies.Add(one);
            }
            one.Paint.SetColor(Tint, new Color(color.r * _top, color.g * _top, color.b * _top, 1f)); return one.Sparks;
        }

        /// <summary>One spark, like SimpleSparksAdapter.Emit: one place on the game's curves decides everything about it. after, s: from now. slower, strong: times.</summary>
        private static void One(SimpleSparksRenderer to, Vector3 at, Vector3 way, float after, float slower, float strong)
        {
            int i = UnityEngine.Random.Range(0, 128); float V(SimpleSparksAdapter.CurveValue c) => c.Values[i]; byte B(SimpleSparksAdapter.ByteCurveValue c) => c.Values[i];
            to.EmitSeg(at, way * (V(_from.SpeedCurve) * slower), Time.time + after, V(_from.GravityCurve), V(_from.DragCurve), V(_from.LifetimeCurve), (byte)Mathf.Clamp(B(_from.EmissionCurve) * strong, 0f, 255f), B(_from.SizeCurve), B(_from.TurbulenceAmplitudeCurve), B(_from.TurbulenceFrequencyCurve));
        }

        /// <summary>Flash and sparks at the moment of the hit. flash: of the game's, 0 to 1.</summary>
        internal static void Hit(Vector3 at, Vector3 normal, Color color, int sparks, float flash)
        {
            var place = at + normal * .01f; if (flash > .01f) { Flash(_flash, place, normal, color, flash); Flash(_burst, place, normal, color, flash); }
            if (sparks <= 0) return; var to = Of(color); for (int i = 0; i < sparks; i++) One(to, place, normal + UnityEngine.Random.onUnitSphere, 0f, 1f, 1f);
        }

        /// <summary>The sparks that come out of the hole for as long as the bullet burns, all at once: each has its own start.</summary>
        internal static void Burn(Vector3 at, Vector3 normal, Color color, int sparks, float lasts)
        {
            if (sparks <= 0) return; var place = at + normal * .01f; var to = Of(color);
            for (int i = 0; i < sparks; i++) { float when = lasts * .85f * (i + UnityEngine.Random.value) / sparks; One(to, place, normal + UnityEngine.Random.onUnitSphere, when, .55f, .4f + .6f * HitShape.Left(when / lasts)); }
        }

        private static void Flash(ParticleSystemAdapter by, Vector3 at, Vector3 normal, Color color, float strong)
        {
            if (by == null || by.ParticleSystemObject == null) return; var was = by.Color; byte P(byte game, float part) => (byte)Mathf.Clamp(game * Mathf.Pow(Mathf.Clamp01(part * strong), 1f / 2.2f), 0f, 255f);
            try { by.Color = new Color32(P(was.r, color.r), P(was.g, color.g), P(was.b, color.b), was.a); by.Emit(at, normal); } finally { by.Color = was; }
        }
    }
}