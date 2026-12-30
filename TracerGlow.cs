using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
#if SPT41
using GameList = System.Collections.Generic.List<TracersLight.TracerInfo>;
#else
using GameList = Il2CppSystem.Collections.Generic.List<TracersLight.TracerInfo>;
#endif

namespace DynamicLights
{
    /// <summary>
    /// The game keeps a list of the tracers in this picture (TracersLight.TracerInfos) and draws a streak for each. This adds a halo and a core to the drawing, and puts lights along the
    /// path. It works from the list alone.
    /// </summary>
    internal static class TracerGlow
    {
        private struct Path { public Vector3 Place, Way; public Color Color; public float Length, Far, Strength; }

        private static bool _inside, _told; private static int _errors, _seen = -10, _mask, _lit, _most, _pictures; private static long _cost, _worst;
        private static readonly List<Path> Paths = new List<Path>(); private static readonly List<Light> Pool = new List<Light>(); private static GameObject _root;
        private static readonly Comparison<Path> Nearest = (a, b) => a.Far.CompareTo(b.Far);

        /// <summary>After the game has drawn its tracers. Can run twice in a picture: the list is always left as it was found.</summary>
        public static void Drawn(TracersLight __instance)
        {
            if (_inside || _errors >= 5) return; _inside = true;
            try
            {
                var list = __instance.Tracers(); int n = list == null ? 0 : list.Count;
                Layers.Clear(); if (n == 0 || !Plugin.On.Value || !Visuals.On.Value) { Dark(0); return; }
                long since = Stopwatch.GetTimestamp(); _seen = Time.frameCount; if (!_told) Tell(__instance);
                if (Visuals.Lit.Value) Shine(__instance, list, n); else Dark(0);
                if (Visuals.Round.Value || Visuals.LikeTheGame) Reshape(__instance, list, n); else if (Visuals.Glow.Value) Thicken(__instance, list, n);
                long took = Stopwatch.GetTimestamp() - since; _cost += took; _worst = Math.Max(_worst, took); _pictures++; _most = Math.Max(_most, n);
            }
            catch (Exception e) { if (++_errors <= 5) Plugin.Log.LogError(e); try { Dark(0); } catch (Exception) { } }
            finally { _inside = false; }
        }

        public static void Emptied() { if (!_inside) { Dark(0); Layers.Clear(); Mine.Clear(); } }

        /// <summary>The raid may end while a tracer flies: then nobody draws any more and the lights have to go out.</summary>
        internal static void Watch()
        {
            if (Time.frameCount > _seen + 2) { if (_lit > 0) Dark(0); if (Layers.Count > 0) Layers.Clear(); }
            if (_pictures > 0 && Time.frameCount > _seen + 3000) // a while without tracers
            {
                double ms = 1000.0 / Stopwatch.Frequency;
                Plugin.Log.LogDebug(FormattableString.Invariant($"{_pictures} pictures with tracers, up to {_most} at once: {_cost * ms / _pictures:0.00} ms each, worst {_worst * ms:0.0} ms (without the work of the graphics card)")); _pictures = _most = 0; _cost = _worst = 0;
            }
        }

        // ---------------------------------------------------------------- light

        private static void Shine(TracersLight game, GameList list, int n)
        {
            var camera = Camera.main; if (camera == null) { Dark(0); return; }
            var eye = camera.transform.position; float within = Visuals.Within.Value, dt = Mathf.Min(Time.deltaTime, .1f); Paths.Clear();
            for (int i = 0; i < n; i++)
            {
                var t = list[i]; var color = t.CurrentTracerColor; bool same = (Visuals.Same.Value || Visuals.LikeTheGame) && Fits(t, i, game); if (same) color = Evened(color); float top = Mathf.Max(color.r, Mathf.Max(color.g, color.b)); if (top <= 0f || color.a <= .01f) continue;
                bool grenade = t.BackCurrentTracerColor.a <= 0f; float speed = t.Speed / Mathf.Max(1e-5f, grenade ? game._grenadeSpeedModifier : game._speedModifier);
                var p = new Path { Place = t.PositionShift, Way = t.Direction, Color = new Color(color.r / top, color.g / top, color.b / top), Strength = Mathf.Clamp01(color.a) * (same ? TracerSame.Light(new System.Numerics.Vector3(color.r, color.g, color.b)) : 1f) };
                p.Length = grenade ? 1f : Mathf.Min(60f, Mathf.Max(Visuals.Length.Value, speed * dt));
                float along = Mathf.Clamp(Vector3.Dot(p.Place - eye, p.Way), 0f, p.Length); p.Far = (p.Place - p.Way * along - eye).magnitude; if (p.Far < within) Paths.Add(p); // from the nearest point of the path
            }
            if (Paths.Count > 1) Paths.Sort(Nearest);
            int used = 0, tracers = Math.Min(Paths.Count, Visuals.Most.Value); float reach = Visuals.Reach.Value;
            for (int i = 0; i < tracers; i++)
            {
                var p = Paths[i];
                // Not back through a wall it came around or bounced off.
                if (Physics.Raycast(p.Place - p.Way * .05f, -p.Way, out var hit, p.Length, Solid, QueryTriggerInteraction.Ignore)) p.Length = Mathf.Max(.2f, hit.distance);
                int lamps = Mathf.Clamp(Mathf.CeilToInt(p.Length / (reach * .3f)), 1, Visuals.Lamps.Value); float step = p.Length / lamps;
                float each = Visuals.Bright.Value * p.Strength * Mathf.Clamp(step / (reach * .5f), .3f, 1f); // the closer together, the weaker each: the path stays as bright
                for (int k = 0; k < lamps; k++)
                {
                    var l = Lamp(used++); var at = p.Place - p.Way * (step * (k + .5f)); float share = Off(ref at, p.Way); l.transform.position = at; l.color = p.Color; l.range = reach; l.intensity = each * (1f - .5f * k / lamps) * share; if (!l.enabled) l.enabled = true;
                }
            }
            Dark(used);
        }

        /// <summary>A bullet, not a flare or a splinter.</summary>
        private static bool Fits(TracersLight.TracerInfo t, int i, TracersLight game) { var c = t.CurrentTracerColor; return t.BackCurrentTracerColor.a > 0f && TracerSame.Fits(new System.Numerics.Vector3(c.r, c.g, c.b)) && TracerKind.At(i, t.Speed / Mathf.Max(1e-5f, game._speedModifier), t.PositionShift, out _) != TracerKind.Kind.Flare; }
        private static Color Evened(Color c) { var e = TracerSame.Color(new System.Numerics.Vector3(c.r, c.g, c.b), Visuals.Glow.Value ? Visuals.Core.Value : 0f); return new Color(e.X, e.Y, e.Z, c.a); }

        private static int Solid => _mask != 0 ? _mask : _mask = LayerMask.GetMask("HighPolyCollider", "Terrain");

        /// <summary>
        /// A light a few cm from what the bullet is about to hit makes a white spot that hides the sparks. It is kept half a meter away, and on metal it is turned down like the light of the
        /// hit itself. Returns the share of the intensity.
        /// </summary>
        private static float Off(ref Vector3 at, Vector3 way)
        {
            if (!Physics.Raycast(at, way, out var hit, 1.5f, Solid, QueryTriggerInteraction.Ignore)) return 1f; float off = -Vector3.Dot(way, hit.normal) * hit.distance; if (off < .5f) at += hit.normal * (.5f - Mathf.Max(0f, off));
            var on = hit.collider.GetComponentInParent<EFT.Ballistics.BallisticCollider>(); return on != null && MetalLight.Is(on.TypeOfMaterial) ? MetalLight.Share(Visuals.Metal.Value) * Mathf.Clamp(off / 1.5f, .33f, 1f) : 1f;
        }

        internal const string Root = "Dynamic tracer light";
        /// <summary>The raid is over. A mod that lists all lights at the start of the next raid must not take ours for lamps of the map.</summary>
        internal static void Drop() { Dark(0); Pool.Clear(); if (_root != null) UnityEngine.Object.Destroy(_root); _root = null; }

        private static Light Lamp(int i)
        {
            if (_root == null) { Pool.Clear(); _root = new GameObject(Root); UnityEngine.Object.DontDestroyOnLoad(_root); }
            while (Pool.Count <= i)
            {
                var g = new GameObject("lamp"); g.transform.SetParent(_root.transform, false); var l = g.AddComponent<Light>();
                l.type = LightType.Point; l.shadows = LightShadows.None; l.bounceIntensity = 0f; l.enabled = false; Pool.Add(l);
            }
            return Pool[i];
        }

        /// <summary>All lights from this one on go out.</summary>
        private static void Dark(int from) { for (int i = from; i < _lit && i < Pool.Count; i++) { var l = Pool[i]; if (l != null) l.enabled = false; } _lit = from; }

        // ---------------------------------------------------------------- glow

        private static void Thicken(TracersLight game, GameList list, int n)
        {
            float core = Visuals.Core.Value, halo = Visuals.Halo.Value * .01f, wide = Visuals.HaloSize.Value; if (core <= 0f && halo <= 0f) return;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    var t = list[i]; Color c = t.CurrentTracerColor, b = t.BackCurrentTracerColor;
                    if (halo > 0f) { var hc = c; hc.a *= halo; var hb = b; hb.a *= halo * .3f; list.Add(new TracersLight.TracerInfo(t.PositionShift, t.Direction, hc, hb, t.SizePercent * wide, t.Speed)); }
                    if (core > 0f)
                    {
                        float top = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); var hot = Color.Lerp(c, new Color(top, top, top, c.a), .6f); hot.r *= core; hot.g *= core; hot.b *= core; hot.a = c.a; var tail = hot; tail.a = b.a * .5f;
                        list.Add(new TracersLight.TracerInfo(t.PositionShift, t.Direction, hot, tail, t.SizePercent * .5f, t.Speed * .6f));
                    }
                }
                game.UpdateTracers();
            }
            finally { for (int i = list.Count - 1; i >= n; i--) list.RemoveAt(i); }
        }

        // ---------------------------------------------------------------- shape

        private static readonly List<TracerShape.Layer> Layers = new List<TracerShape.Layer>(); private static TracersLight _game; private static bool _asked; private static int _late = -10;
        private struct Own { public int From, To; public float Length; }
        private static readonly List<Own> Mine = new List<Own>(); private static bool _lost;
        private static System.Numerics.Vector3[] _at = Array.Empty<System.Numerics.Vector3>(); private static System.Numerics.Vector2[] _uv; private static System.Numerics.Vector4[] _color; private static int[] _tri;

        /// <summary>One round streak that faces the camera in place of the game's two crossed sheets, which look like a plus sign from the front.</summary>
        private static void Reshape(TracersLight game, GameList list, int n)
        {
            bool glow = Visuals.Glow.Value; float core = glow ? Visuals.Core.Value : 0f, halo = glow ? Visuals.Halo.Value * .01f : 0f, wide = Visuals.HaloSize.Value; _game = game; var camera = Camera.main; bool plain = Visuals.LikeTheGame, same = Visuals.Same.Value && !plain; if (same) TracerSame.Learn(x => game._sizeTimeCurve.Evaluate(x));
            Mine.Clear(); for (int i = 0; i < n; i++)
            {
                int first = Layers.Count; float all = 0f; var t = list[i]; var c = t.CurrentTracerColor; if (t.SizePercent <= 0f || c.a <= .003f) continue; var p = t.PositionShift; var w = t.Direction; if (w.sqrMagnitude < .5f) continue; float size = t.SizePercent, length = t.Speed;
                float per = game._speedModifier, speed = length / Mathf.Max(1e-5f, per); bool bullet = Fits(t, i, game); if (same && bullet) { size = TracerSame.Width(size, speed); length = Mathf.Max(length, TracerSame.Pace * per); c = Evened(c); }
                var at = new System.Numerics.Vector3(p.x, p.y, p.z); var way = new System.Numerics.Vector3(w.x, w.y, w.z); var color = new System.Numerics.Vector4(c.r, c.g, c.b, c.a);
                if (plain) { var b = t.BackCurrentTracerColor; all = length; Layers.AddRange(TracerLayers.Same(at, way, color, new System.Numerics.Vector4(b.r, b.g, b.b, b.a), size, length)); }
                else if (bullet && Visuals.Laser.Value && TracerKind.At(i, speed, p, out float flown) == TracerKind.Kind.Rifle)
                {
                    float line = Mathf.Min(length * Visuals.LaserLong.Value, Mathf.Max(flown, .2f)); // not back into the gun
                    if (camera != null) { var from = p - camera.transform.position; float far = from.magnitude, away = Mathf.InverseLerp(.9f, .99f, Vector3.Dot(from, w) / Mathf.Max(.1f, far)); line = Mathf.Lerp(line, Mathf.Min(line, Mathf.Max(far * .5f, .2f)), away); } // your own shots: the end stays away from the eye, or it would fill the sight
                    if (Physics.Raycast(p - w * .05f, -w, out var hit, line, Solid, QueryTriggerInteraction.Ignore)) line = Mathf.Max(.2f, hit.distance); // not through a wall it bounced off
                    all = line; Layers.AddRange(TracerLayers.Laser(at, way, color, size, line, core, halo, wide, Visuals.LaserThick.Value * .01f, Visuals.LaserBright.Value));
                }
                else { all = length; Layers.AddRange(TracerLayers.Of(at, way, color, size, length, core, halo, wide)); }
                if (bullet && TracerKind.Mine(i)) Mine.Add(new Own { From = first, To = Layers.Count, Length = all });
            }
            // The camera moves after this. So the shape turns to it right before the picture is made, and here only if that does not work.
            if (!_asked) { _asked = true; try { Game.BeforePicture(Late); } catch (Exception e) { Plugin.Log.LogWarning($"Tracers face the camera of the picture before: {e.Message}"); } }
            if (Time.frameCount > _late + 2) Mold();
        }

        private static void Late()
        {
            _late = Time.frameCount; if (Layers.Count == 0 || _errors >= 5) return;
            try { long since = Stopwatch.GetTimestamp(); Mold(); _cost += Stopwatch.GetTimestamp() - since; } catch (Exception e) { if (++_errors <= 5) Plugin.Log.LogError(e); }
        }

        /// <summary>Right before the picture, when gun and camera are where they will be seen.</summary>
        private static void Hold()
        {
            if (Mine.Count == 0 || _lost) return;
            try
            {
                var world = Comfort.Common.Singleton<EFT.GameWorld>.Instantiated ? Comfort.Common.Singleton<EFT.GameWorld>.Instance : null; var me = world == null ? null : world.MainPlayer; if (me == null) return;
                var port = me.HandsController?.TryCast<EFT.Player.FirearmController>()?.CurrentFireport; if (port == null || port.Original == null) return; var m = port.position; var muzzle = new System.Numerics.Vector3(m.x, m.y, m.z);
                foreach (var own in Mine)
                {
                    if (own.To > Layers.Count || own.From >= own.To || own.Length <= 0f) continue; var way = Layers[own.From].Way; float length = own.Length; if (!TracerLayers.Attach(Layers[own.From].Place, muzzle, ref way, ref length)) continue;
                    for (int i = own.From; i < own.To; i++) { var layer = Layers[i]; layer.Way = way; layer.Long *= length / own.Length; Layers[i] = layer; }
                }
                Mine.Clear(); // once for each picture
            }
            catch (Exception e) { _lost = true; Plugin.Log.LogError($"Muzzle not found, own tracers end where the shot was fired: {e}"); }
        }

        private static void Mold()
        {
            Hold();
            var camera = Camera.main; if (camera == null || _game == null || _game._tracersMF == null) return; var e = camera.transform.position; var u = camera.transform.up; int p = 0, t = 0;
            if (_at.Length < Layers.Count * TracerShape.Points) { int size = Layers.Count * 2; _at = new System.Numerics.Vector3[size * TracerShape.Points]; _uv = new System.Numerics.Vector2[_at.Length]; _color = new System.Numerics.Vector4[_at.Length]; _tri = new int[size * TracerShape.Corners]; }
            var eye = new System.Numerics.Vector3(e.x, e.y, e.z); var up = new System.Numerics.Vector3(u.x, u.y, u.z);
            foreach (var layer in Layers) TracerShape.Add(layer, eye, up, _at, _uv, _color, _tri, ref p, ref t);
            var mesh = _game._tracersMF.mesh; mesh.Clear(); if (t == 0) return;
            mesh.vertices = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector3, Vector3>(_at.AsSpan(0, p)).ToArray(); mesh.uv = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector2, Vector2>(_uv.AsSpan(0, p)).ToArray();
            mesh.colors = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector4, Color>(_color.AsSpan(0, p)).ToArray(); mesh.triangles = _tri.AsSpan(0, t).ToArray();
        }

        private static void Tell(TracersLight game)
        {
            _told = true; var r = game._tracersMF == null ? null : game._tracersMF.GetComponent<MeshRenderer>(); var skin = r == null ? null : r.sharedMaterial;
            string Curve(AnimationCurve c) => c == null ? "none" : FormattableString.Invariant($"{c.Evaluate(0f):0.000} {c.Evaluate(.05f):0.000} {c.Evaluate(.2f):0.000} {c.Evaluate(.5f):0.000} {c.Evaluate(1f):0.000}");
            Plugin.Log.LogDebug($"First tracer. Drawn with {(skin == null ? "no material" : skin.shader?.name + ", queue " + skin.renderQueue)}, on for {game._maxFlyingTime} s, width {Curve(game._sizeTimeCurve)}, strength {Curve(game._colorAlphaCurve)}; camera {(Camera.main == null ? "missing" : Camera.main.actualRenderingPath.ToString())}");
        }
    }
}
