using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
#if SPT41
using Systems.Effects;
#else
using Il2CppSystems.Effects;
#endif
using JsonType;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>A tracer round hits the ground or a thing: a flash, sparks and light in its color, see HitShape. In addition to what the game shows, which stays as it is.</summary>
    internal static class TracerHit
    {
        private struct Now { public HitShape.Hit Hit; public float Since, Far; public Vector3 At, Normal; public Color Color; public float Strength; public bool Game, Metal; }

        private const string Name = "Dynamic tracer hit"; internal const string Root = Name;
        private static readonly List<Now> All = new List<Now>(); private static readonly List<(Vector3 At, Vector3 Normal, float Since, bool Bright)> Steel = new List<(Vector3, Vector3, float, bool)>(); private static readonly List<(Vector3 At, Vector3 Normal, float Since, Color Color)> Glows = new List<(Vector3, Vector3, float, Color)>(); private static readonly Color SparkColor = new Color(1f, .68f, .36f); private static readonly Color SteelColor = new Color(1f, .83f, .45f); /* the color of the game's own light there */ private static readonly List<TracerShape.Layer> Layers = new List<TracerShape.Layer>(); private static readonly List<(Light Near, Light Out)> Pool = new List<(Light, Light)>();
        private static GameObject _root; private static Mesh _mesh; private static MeshRenderer _picture; private static TracersLight _game; private static float _search; private static int _lit, _errors, _said; private static bool _drawn;
        private static System.Numerics.Vector3[] _at = Array.Empty<System.Numerics.Vector3>(); private static System.Numerics.Vector2[] _uv; private static System.Numerics.Vector4[] _color; private static int[] _tri;
        private static readonly Comparison<Now> Nearest = (a, b) => a.Far.CompareTo(b.Far);

        private static bool Struck => _errors < 5 && Plugin.On.Value && Visuals.SteelOn.Value && Visuals.SteelChance.Value > 0f;
        private static bool Wanted => _errors < 5 && Plugin.On.Value && Visuals.On.Value && Visuals.Hits.Value;

        // ---------------------------------------------------------------- hits

        /// <summary>After EffectsCommutator.PlayHitEffect, the game's own flash, dust and sound for a bullet that lands. People do not spark.</summary>
        public static void Landed(Shot __0, PlayerHitInfo __1, bool __runOriginal)
        {
            if (!__runOriginal || !Wanted && !Struck && !MetalLight.Replaced || __0 == null || __1 != null) return;
            try
            {
                var from = __0.Parent; // set: it bounced off something or went through it before, and still burns. Not for the splinters of a bullet that broke up.
                if (!__0.IsForwardHit || from != null && from.BulletState == Shot.EBulletState.FragmentationHit) return; var on = __0.HittedBallisticCollider; if (on == null) return;
                if (!Tracer(__0, on, from)) Strike(__0.HitPoint, __0.HitNormal, (int)on.TypeOfMaterial);
            }
            catch (Exception e) { Failed(e); }
        }

        /// <summary>False: no tracer, or one that just hits this time.</summary>
        private static bool Tracer(Shot __0, BallisticCollider on, Shot from)
        {
                if (!Wanted || HitShape.Luck(N(__0.HitPoint)) * 100f >= Visuals.HitChance.Value) return false; var round = __0.Ammo?.TryCast<Ammo>(); if (round == null || !round.Tracer) return false;
                var game = Game(); if (game != null && __0.GetTimeSinceShot > game._maxFlyingTime) return false; // burnt out
                var state = __0.BulletState; string caliber = round.Template?.TryCast<AmmoTemplate>()?.Caliber;
                if (_said < 5) { _said++; Plugin.Log.LogDebug($"Tracer hit: {caliber} on {on.TypeOfMaterial}, {state}{(from == null ? "" : ", after a " + from.BulletState)}, {__0.VelocityMagnitude:0} m/s"); }
                Add(__0.HitPoint, __0.HitNormal, __0.Direction, caliber, TaxonomyColorExtension.ToColor(round.TracerColor), on.TypeOfMaterial, state == Shot.EBulletState.StopHit || state == Shot.EBulletState.FragmentationHit, state == Shot.EBulletState.StopHit && HitShape.Luck(N(__0.HitPoint) + new System.Numerics.Vector3(7f, 3f, 11f)) * 100f < Visuals.BurnShare.Value); return true;
        }

        /// <summary>Any bullet on steel: a short, weak light in place of the one of the game, see MetalLight, and now and then a brighter one. The sparks there are those of the game. material: number of the game's MaterialType. Found by name by other mods, so keep it.</summary>
        public static void Strike(Vector3 at, Vector3 normal, int material)
        {
            if (!Struck && !MetalLight.Replaced || normal.sqrMagnitude < .5f || !MetalLight.Is((MaterialType)material)) return; bool bright = Struck && HitShape.Luck(N(at) + new System.Numerics.Vector3(3f, 13f, 1f)) * 100f < Visuals.SteelChance.Value; if (!bright && !MetalLight.Replaced) return;
            var camera = Camera.main; if (camera == null || (camera.transform.position - at).sqrMagnitude > Visuals.Within.Value * Visuals.Within.Value) return;
            float now = Time.time; Glowing(at, normal, SparkColor); foreach (var one in Steel) if (now - one.Since < .03f && (one.At - at).sqrMagnitude < 1f) return; // the other pellets of the same shot
            while (Steel.Count >= 7) Steel.RemoveAt(0); if (MetalLight.Replaced) Steel.Add((at, normal.normalized, now, false)); if (bright) Steel.Add((at, normal.normalized, now, true));
        }

        /// <summary>A small glow where the white flash of the game was, see MetalLight.</summary>
        private static void Glowing(Vector3 at, Vector3 normal, Color color)
        {
            if (!MetalLight.Replaced || Visuals.SparkGlow.Value <= 0f) return; float now = Time.time; foreach (var one in Glows) if (now - one.Since < .03f && (one.At - at).sqrMagnitude < .02f) return; // pellets side by side would add up
            while (Glows.Count >= 16) Glows.RemoveAt(0); Glows.Add((at, normal.normalized, now, color));
        }

        /// <summary>For mods whose bullets are not those of the game. material: number of the game's MaterialType. Found by name, so keep it.</summary>
        public static void Tell(Vector3 at, Vector3 normal, Vector3 way, string caliber, Color color, int material) { if (!Wanted || UnityEngine.Random.value * 100f >= Visuals.HitChance.Value) Strike(at, normal, material); else try { Add(at, normal, way, caliber, color, (MaterialType)material, true, UnityEngine.Random.value * 100f < Visuals.BurnShare.Value); } catch (Exception e) { Failed(e); } }

        private static void Add(Vector3 at, Vector3 normal, Vector3 way, string caliber, Color c, MaterialType material, bool stuck, bool burns)
        {
            var color = new System.Numerics.Vector3(c.r, c.g, c.b); if (!TracerSame.Fits(color) || TracerKind.Of(caliber) == TracerKind.Kind.Flare || normal.sqrMagnitude < .5f || way.sqrMagnitude < 1e-6f) return;
            if (material == MaterialType.Body || material == MaterialType.BodyArmor || material == MaterialType.Helmet || material == MaterialType.HelmetRicochet || material == MaterialType.GlassVisor) return;
            var camera = Camera.main; if (camera == null || (camera.transform.position - at).sqrMagnitude > Visuals.Within.Value * Visuals.Within.Value) return;
            float now = Time.time; foreach (var one in All) if (now - one.Since < .02f && (one.At - at).sqrMagnitude < 1e-4f) return; // the same bullet twice
            if (Visuals.Same.Value || Visuals.LikeTheGame) color = TracerSame.Color(color, Visuals.Glow.Value ? Visuals.Core.Value : 0f); float top = Mathf.Max(color.X, Mathf.Max(color.Y, color.Z));
            var on = On(material); stuck &= on == HitShape.Ground.Hard || on == HitShape.Ground.Soft; normal = normal.normalized; way = way.normalized;
            while (All.Count >= Visuals.HitsMost.Value) All.RemoveAt(0); // the oldest
            var paint = new Color(color.X / top, color.Y / top, color.Z / top); if (MetalLight.Is(material)) Glowing(at, normal, paint); float burn = burns && stuck ? Visuals.BurnTime.Value * (.6f + .8f * HitShape.Luck(N(at) - new System.Numerics.Vector3(5f, 9f, 2f))) : 0f; bool game = false;
            try
            {
                game = GameSparks.Ready(); if (!game) { }
                else if (burn > 0f) { float bright = Visuals.BurnBright.Value * .01f; GameSparks.Burn(at, normal, new Color(paint.r * bright, paint.g * bright, paint.b * bright), Mathf.RoundToInt(Visuals.Sparks.Value * Mathf.Clamp(burn, .5f, 6f) * 1.3f), burn); }
                else GameSparks.Hit(at, normal, paint, HitShape.Many(Visuals.Sparks.Value, on), MetalLight.Is(material) ? 0f : Visuals.HitFlash.Value * .01f * 1.6f * (on == HitShape.Ground.Hard || on == HitShape.Ground.Soft ? 1f : .5f));
            }
            catch (Exception e) { game = false; GameSparks.Broken(e); }
            if (game && burn <= 0f) stuck = false; // no glow on the ground afterwards, the game has none
            All.Add(new Now { Since = now, At = at, Normal = normal, Game = game, Metal = MetalLight.Is(material), Color = paint, Strength = Visuals.Same.Value || Visuals.LikeTheGame ? TracerSame.Light(color) : 1f,
                Hit = new HitShape.Hit { At = N(at), Normal = N(normal), Way = N(way), Color = new System.Numerics.Vector4(color, 1f), On = on, Stuck = stuck, Burn = burn } });
        }

        private static HitShape.Ground On(MaterialType m)
        {
            switch (m)
            {
                case MaterialType.Water: case MaterialType.WaterPuddle: case MaterialType.Swamp: return HitShape.Ground.Water;
                case MaterialType.Cardboard: case MaterialType.Chainfence: case MaterialType.Fabric: case MaterialType.GarbagePaper: case MaterialType.Glass: case MaterialType.GlassShattered: case MaterialType.GrassHigh: return HitShape.Ground.Thin;
                case MaterialType.Asphalt: case MaterialType.Concrete: case MaterialType.GarbageMetal: case MaterialType.Grate: case MaterialType.Gravel: case MaterialType.MetalThin: case MaterialType.MetalThick: case MaterialType.MetalNoDecal: case MaterialType.Pebbles: case MaterialType.Stone: case MaterialType.Tile: case MaterialType.GenericHard: return HitShape.Ground.Hard;
                default: return HitShape.Ground.Soft;
            }
        }

        // ---------------------------------------------------------------- picture

        /// <summary>Every frame, after everything has moved.</summary>
        internal static void Tick()
        {
            if (All.Count == 0 && Steel.Count == 0 && Glows.Count == 0) { if (_drawn || _lit > 0) Clear(); return; }
            if (!Wanted) All.Clear(); if (!Struck && !MetalLight.Replaced) Steel.Clear(); if (!MetalLight.Replaced) Glows.Clear(); if (All.Count == 0 && Steel.Count == 0 && Glows.Count == 0) { Clear(); return; }
            try
            {
                var camera = Camera.main; var game = Game(); if (camera == null) { All.Clear(); Steel.Clear(); Glows.Clear(); Clear(); return; } if (game == null) All.Clear();
                float now = Time.time, glow = 1.5f, dim = MetalLight.Share(Visuals.Metal.Value), core = Visuals.Core.Value; var eye = camera.transform.position; Layers.Clear();
                for (int i = All.Count - 1; i >= 0; i--)
                {
                    var one = All[i]; float age = now - one.Since; if (age > HitShape.Lasts(one.Hit, glow)) { All.RemoveAt(i); continue; }
                    one.Far = (one.At - eye).sqrMagnitude; All[i] = one; if (one.Game) { if (one.Hit.Burn > 0f) HitShape.Point(one.Hit, age, Mathf.Sqrt(one.Far), Visuals.BurnBright.Value * .01f * (one.Metal ? Visuals.Metal.Value * .01f : 1f), Layers); } else if (one.Hit.Burn > 0f) HitShape.Burning(one.Hit, age, Visuals.Sparks.Value, Mathf.Sqrt(one.Far), Visuals.BurnBright.Value * .01f, Layers); else HitShape.Add(one.Hit, age, Visuals.Sparks.Value, glow, core, Mathf.Sqrt(one.Far), Visuals.HitFlash.Value * .01f, Layers);
                }
                for (int i = Steel.Count - 1; i >= 0; i--) if (now - Steel[i].Since >= HitShape.SteelLasts) Steel.RemoveAt(i);
                for (int i = Glows.Count - 1; i >= 0; i--) { var g = Glows[i]; if (now - g.Since >= HitShape.SparkleLasts) Glows.RemoveAt(i); else HitShape.Sparkle(N(g.At), N(g.Normal), new System.Numerics.Vector3(g.Color.r, g.Color.g, g.Color.b), now - g.Since, N(eye), Visuals.SparkGlow.Value * .01f, Layers); }
                Light(now, glow, dim); if (Layers.Count > 0 && game != null) Draw(camera, game); else if (_drawn) { _drawn = false; if (_mesh != null) _mesh.Clear(); }
            }
            catch (Exception e) { Failed(e); }
        }

        /// <summary>A small light for the surface itself and one that only shines away from it: without costly shadows, no light on the other side of the wall.</summary>
        private static void Light(float now, float glow, float dim)
        {
            int used = 0; float bright = Visuals.HitBright.Value; var by = new List<Now>(All); if (by.Count > 1) by.Sort(Nearest);
            foreach (var one in by)
            {
                if (used >= 4 || bright <= 0f) break; float strong = (one.Hit.Burn > 0f ? Visuals.LitBurn.Value * .01f : 1f) * HitShape.Light(one.Hit, now - one.Since, glow, Visuals.LitHit.Value * .01f) * bright * one.Strength * (one.Metal ? dim : 1f); if (strong < .01f) continue;
                Shine(used++, one.At, one.Normal, one.Color, strong, Visuals.Reach.Value * .75f, one.Metal ? 0f : 1f); // metal would mirror a light that close
            }
            for (int i = Steel.Count - 1, most = used + 4; i >= 0 && used < most; i--) { bool more = Steel[i].Bright; float strong = HitShape.Steel(now - Steel[i].Since) * (more ? Visuals.SteelBright.Value : 2f) * dim; if (strong >= .01f) Shine(used++, Steel[i].At, Steel[i].Normal, SteelColor, strong, more ? Visuals.SteelReach.Value : 1.5f, 0f); } // 2 and 1.5 m: as the game has it there
            for (int i = used; i < _lit && i < Pool.Count; i++) { if (Pool[i].Near != null) Pool[i].Near.enabled = false; if (Pool[i].Out != null) Pool[i].Out.enabled = false; } _lit = used;
        }

        private static void Shine(int lamp, Vector3 at, Vector3 normal, Color color, float strong, float reach, float close)
        {
            var (near, off) = Lamp(lamp); near.transform.position = at + normal * .3f; near.color = color; near.range = Mathf.Min(1.4f, reach); near.intensity = strong * close; near.enabled = close > 0f; // 0: only away from the surface
            off.transform.position = at + normal * .1f; off.transform.rotation = Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up); off.color = color; off.range = reach; off.intensity = strong; off.enabled = true;
        }

        private static void Draw(Camera camera, TracersLight game)
        {
            var e = camera.transform.position; var u = camera.transform.up; int p = 0, t = 0;
            if (_at.Length < Layers.Count * TracerShape.Points) { int size = Layers.Count * 2; _at = new System.Numerics.Vector3[size * TracerShape.Points]; _uv = new System.Numerics.Vector2[_at.Length]; _color = new System.Numerics.Vector4[_at.Length]; _tri = new int[size * TracerShape.Corners]; }
            foreach (var layer in Layers) TracerShape.Add(layer, N(e), N(u), _at, _uv, _color, _tri, ref p, ref t);
            Base(); if (_picture == null)
            {
                var skin = game._tracersMF == null ? null : game._tracersMF.GetComponent<MeshRenderer>(); if (skin == null) return;
                _mesh = new Mesh { name = Name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; _mesh.MarkDynamic(); var g = new GameObject("sparks"); g.transform.SetParent(_root.transform, false); g.layer = game._tracersMF.gameObject.layer; g.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _picture = g.AddComponent<MeshRenderer>(); _picture.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _picture.receiveShadows = false; _picture.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; _picture.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
            var paint = game._tracersMF.GetComponent<MeshRenderer>(); if (paint != null) _picture.sharedMaterial = paint.sharedMaterial;
            _mesh.Clear(); _drawn = t > 0; if (t == 0) return;
            _mesh.vertices = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector3, Vector3>(_at.AsSpan(0, p)).ToArray(); _mesh.uv = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector2, Vector2>(_uv.AsSpan(0, p)).ToArray();
            _mesh.colors = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector4, Color>(_color.AsSpan(0, p)).ToArray(); _mesh.triangles = _tri.AsSpan(0, t).ToArray();
        }

        private static void Clear()
        {
            _drawn = false; if (_mesh != null) _mesh.Clear(); for (int i = 0; i < _lit && i < Pool.Count; i++) { if (Pool[i].Near != null) Pool[i].Near.enabled = false; if (Pool[i].Out != null) Pool[i].Out.enabled = false; } _lit = 0;
        }

        /// <summary>The raid is over, see TracerGlow.</summary>
        internal static void Drop() { All.Clear(); Steel.Clear(); Glows.Clear(); Clear(); Pool.Clear(); if (_mesh != null) UnityEngine.Object.Destroy(_mesh); if (_root != null) UnityEngine.Object.Destroy(_root); _mesh = null; _root = null; _picture = null; }

        private static void Base() { if (_root != null) return; Pool.Clear(); _picture = null; _root = new GameObject(Name); UnityEngine.Object.DontDestroyOnLoad(_root); }

        private static (Light, Light) Lamp(int i)
        {
            Base(); Light One(LightType type) { var g = new GameObject("lamp"); g.transform.SetParent(_root.transform, false); var l = g.AddComponent<Light>(); l.type = type; l.shadows = LightShadows.None; l.bounceIntensity = 0f; l.enabled = false; if (type == LightType.Spot) { l.spotAngle = 165f; l.innerSpotAngle = 100f; } return l; }
            while (Pool.Count <= i) Pool.Add((One(LightType.Point), One(LightType.Spot))); return Pool[i];
        }

        private static TracersLight Game()
        {
            if (_game != null) return _game; if (Time.unscaledTime < _search) return null; _search = Time.unscaledTime + 2f; return _game = UnityEngine.Object.FindFirstObjectByType<TracersLight>();
        }

        private static System.Numerics.Vector3 N(Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
        private static void Failed(Exception e) { if (++_errors <= 5) Plugin.Log.LogError($"Tracer hit: {e}"); if (_errors >= 5) { All.Clear(); Steel.Clear(); Glows.Clear(); try { Clear(); } catch (Exception) { } } }
    }
}