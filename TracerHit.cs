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
    /// <summary>
    /// A tracer round hits the ground or a thing: a flash, sparks and light in its color, see HitShape. In
    /// addition to what the game shows, which stays as it is.
    /// </summary>
    internal static class TracerHit
    {
        private struct ActiveHit
        {
            public HitShape.Hit Shape;
            public float StartTime;
            public float DistanceSquared;
            public Vector3 Position;
            public Vector3 Normal;
            public Color Color;
            public float Strength;
            public bool GameSparks;
            public bool OnMetal;
        }

        private const string ObjectName = "Dynamic tracer hit";
        internal const string RootName = ObjectName;
        private static readonly List<ActiveHit> ActiveHits = new List<ActiveHit>();
        private static readonly List<(Vector3 Position, Vector3 Normal, float Since, bool Bright)> SteelFlashes =
            new List<(Vector3, Vector3, float, bool)>();
        private static readonly List<(Vector3 Position, Vector3 Normal, float Since, Color Color)> Glows =
            new List<(Vector3, Vector3, float, Color)>();
        private static readonly Color SparkColor = new Color(1f, .68f, .36f);

        // the color of the game's own light there
        private static readonly Color SteelColor = new Color(1f, .83f, .45f);
        private static readonly List<TracerShape.Layer> Layers = new List<TracerShape.Layer>();
        private static readonly List<(Light Near, Light Out)> Pool = new List<(Light, Light)>();
        private static GameObject _root;
        private static Mesh _mesh;
        private static MeshRenderer _meshRenderer;
        private static TracersLight _game;
        private static float _nextSearch;
        private static int _litCount;
        private static int _errors;
        private static int _loggedHits;
        private static bool _drawn;
        private static System.Numerics.Vector3[] _positions = Array.Empty<System.Numerics.Vector3>();
        private static System.Numerics.Vector2[] _textureCoordinates;
        private static System.Numerics.Vector4[] _colors;
        private static int[] _triangles;

        private static readonly Comparison<ActiveHit> ByDistance = (first, second) =>
            first.DistanceSquared.CompareTo(second.DistanceSquared);
        private static bool SteelWanted => _errors < 5 && Plugin.On.Value && Visuals.SteelFlash.Value
            && Visuals.SteelChance.Value > 0f;
        private static bool HitsWanted => _errors < 5 && Plugin.On.Value && Visuals.On.Value
            && Visuals.SparksOnHit.Value;

        // ---------------------------------------------------------------- hits

        /// <summary>
        /// After EffectsCommutator.PlayHitEffect, the game's own flash, dust and sound for a bullet that lands.
        /// People do not spark.
        /// </summary>
        public static void AfterBulletHit(Shot __0, PlayerHitInfo __1, bool __runOriginal)
        {
            if (__0 != null)
            {
                TracerGlow.BulletLanded(__0);
            }

            if (!__runOriginal || !HitsWanted && !SteelWanted && !MetalLight.Replaced || __0 == null || __1 != null)
            {
                return;
            }

            try
            {
                // set: it bounced off something or went through it before, and still burns. Not for the
                // splinters of a bullet that broke up.
                var parentShot = __0.Parent;

                if (!__0.IsForwardHit || parentShot != null
                    && parentShot.BulletState == Shot.EBulletState.FragmentationHit)
                {
                    return;
                }

                var collider = __0.HittedBallisticCollider;

                if (collider == null)
                {
                    return;
                }

                if (!TryAddTracerHit(__0, collider, parentShot))
                {
                    Strike(__0.HitPoint, __0.HitNormal, (int)collider.TypeOfMaterial);
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>False: no tracer, or one that just hits this time.</summary>
        private static bool TryAddTracerHit(Shot __0, BallisticCollider collider, Shot parentShot)
        {
            if (!HitsWanted || HitShape.ChanceAt(ToNumerics(__0.HitPoint)) * 100f >= Visuals.HitChance.Value)
            {
                return false;
            }

            var round = __0.Ammo?.TryCast<Ammo>();

            if (round == null || !round.Tracer)
            {
                return false;
            }

            var game = FindTracersLight();

            if (game != null && __0.GetTimeSinceShot > game._maxFlyingTime || TracerKind.HasBurntOut(__0))
            {
                // burnt out
                return false;
            }

            var state = __0.BulletState;
            string caliber = round.Template?.TryCast<AmmoTemplate>()?.Caliber;

            if (_loggedHits < 5)
            {
                _loggedHits++;
                string before = parentShot == null ? "" : ", after a " + parentShot.BulletState;
                Plugin.Log.LogDebug(
                    $"Tracer hit: {caliber} on {collider.TypeOfMaterial}, "
                    + $"{state}{before}, {__0.VelocityMagnitude:0} m/s");
            }

            AddHit(__0.HitPoint, __0.HitNormal, __0.Direction, caliber,
                TaxonomyColorExtension.ToColor(round.TracerColor), collider.TypeOfMaterial,
                state == Shot.EBulletState.StopHit || state == Shot.EBulletState.FragmentationHit,
                state == Shot.EBulletState.StopHit && HitShape.ChanceAt(ToNumerics(__0.HitPoint)
                + new System.Numerics.Vector3(7f, 3f, 11f)) * 100f < Visuals.BurnShare.Value);
            return true;
        }

        /// <summary>
        /// Any bullet on steel: a short, weak light in place of the one of the game, see MetalLight, and now and
        /// then a brighter one. The sparks there are those of the game. material: number of the game's
        /// MaterialType. Found by name by other mods, so keep it.
        /// </summary>
        public static void Strike(Vector3 position, Vector3 normal, int material)
        {
            if (!SteelWanted && !MetalLight.Replaced || normal.sqrMagnitude < .5f
                || !MetalLight.IsMetal((MaterialType)material))
            {
                return;
            }

            bool bright = SteelWanted && HitShape.ChanceAt(ToNumerics(position)
                + new System.Numerics.Vector3(3f, 13f, 1f)) * 100f < Visuals.SteelChance.Value;

            if (!bright && !MetalLight.Replaced)
            {
                return;
            }

            var camera = Camera.main;

            if (camera == null || (camera.transform.position - position).sqrMagnitude > Visuals.LightRange.Value
                * Visuals.LightRange.Value)
            {
                return;
            }

            float now = Time.time;
            AddMetalGlow(position, normal, SparkColor);

            foreach (var one in SteelFlashes)
            {
                if (now - one.Since < .03f && (one.Position - position).sqrMagnitude < 1f)
                {
                    // the other pellets of the same shot
                    return;
                }
            }

            while (SteelFlashes.Count >= 7)
            {
                SteelFlashes.RemoveAt(0);
            }

            if (MetalLight.Replaced)
            {
                SteelFlashes.Add((position, normal.normalized, now, false));
            }

            if (bright)
            {
                SteelFlashes.Add((position, normal.normalized, now, true));
            }
        }

        /// <summary>A small glow where the white flash of the game was, see MetalLight.</summary>
        private static void AddMetalGlow(Vector3 position, Vector3 normal, Color color)
        {
            if (!MetalLight.Replaced || Visuals.MetalGlowPercent.Value <= 0f)
            {
                return;
            }

            float now = Time.time;

            foreach (var one in Glows)
            {
                if (now - one.Since < .03f && (one.Position - position).sqrMagnitude < .02f)
                {
                    // pellets side by side would add up
                    return;
                }
            }

            while (Glows.Count >= 16)
            {
                Glows.RemoveAt(0);
            }

            Glows.Add((position, normal.normalized, now, color));
        }

        /// <summary>
        /// For mods whose bullets are not those of the game. material: number of the game's MaterialType. Found
        /// by name, so keep it.
        /// </summary>
        public static void Tell(Vector3 position, Vector3 normal, Vector3 direction, string caliber, Color color,
            int material)
        {
            if (!HitsWanted || UnityEngine.Random.value * 100f >= Visuals.HitChance.Value)
            {
                Strike(position, normal, material);
            }
            else
            {
                try
                {
                    AddHit(position, normal, direction, caliber, color, (MaterialType)material, true,
                        UnityEngine.Random.value * 100f < Visuals.BurnShare.Value);
                }
                catch (Exception error)
                {
                    Failed(error);
                }
            }
        }

        private static void AddHit(Vector3 position, Vector3 normal, Vector3 direction, string caliber, Color gameColor,
            MaterialType material, bool stuck, bool burns)
        {
            var color = new System.Numerics.Vector3(gameColor.r, gameColor.g, gameColor.b);

            if (!TracerSame.IsBulletColor(color) || TracerKind.KindOf(caliber) == TracerKind.Kind.Flare
                || normal.sqrMagnitude < .5f || direction.sqrMagnitude < 1e-6f)
            {
                return;
            }

            if (material == MaterialType.Body || material == MaterialType.BodyArmor || material == MaterialType.Helmet
                || material == MaterialType.HelmetRicochet || material == MaterialType.GlassVisor)
            {
                return;
            }

            var camera = Camera.main;

            if (camera == null || (camera.transform.position - position).sqrMagnitude > Visuals.LightRange.Value
                * Visuals.LightRange.Value)
            {
                return;
            }

            float now = Time.time;

            foreach (ActiveHit one in ActiveHits)
            {
                if (now - one.StartTime < .02f && (one.Position - position).sqrMagnitude < 1e-4f)
                {
                    // the same bullet twice
                    return;
                }
            }

            if (Visuals.SameForAllCalibers.Value || Visuals.VanillaLike)
            {
                color = TracerSame.EvenColor(color, Visuals.BrighterGlow.Value ? Visuals.CoreBrightness.Value : 0f);
            }

            float brightest = Mathf.Max(color.X, Mathf.Max(color.Y, color.Z));
            var ground = GroundOf(material);
            stuck &= ground == HitShape.Ground.Hard || ground == HitShape.Ground.Soft;
            normal = normal.normalized;
            direction = direction.normalized;

            while (ActiveHits.Count >= Visuals.MostHits.Value)
            {
                // the oldest
                ActiveHits.RemoveAt(0);
            }

            var tint = new Color(color.X / brightest, color.Y / brightest, color.Z / brightest);

            if (MetalLight.IsMetal(material))
            {
                AddMetalGlow(position, normal, tint);
            }

            float burnTime = burns && stuck
                ? Visuals.BurnTime.Value * (.6f + .8f * HitShape.ChanceAt(ToNumerics(position)
                - new System.Numerics.Vector3(5f, 9f, 2f))) : 0f;
            bool gameSparks = false;

            try
            {
                gameSparks = GameSparks.Ready();

                if (gameSparks && burnTime > 0f)
                {
                    float brightness = Visuals.BurnBrightness.Value * .01f;
                    var burnColor = new Color(tint.r * brightness, tint.g * brightness, tint.b * brightness);
                    int burnSparks = Mathf.RoundToInt(
                        Visuals.SparkCount.Value * Mathf.Clamp(burnTime, .5f, 6f) * 1.3f);
                    GameSparks.Burn(position, normal, burnColor, burnSparks, burnTime);
                }
                else if (gameSparks)
                {
                    bool solidGround = ground == HitShape.Ground.Hard || ground == HitShape.Ground.Soft;
                    float flash = Visuals.HitFlashBrightness.Value * .01f * 1.6f * (solidGround ? 1f : .5f);

                    // metal has its own small glow
                    if (MetalLight.IsMetal(material))
                    {
                        flash = 0f;
                    }

                    int hitSparks = HitShape.SparkCountOn(Visuals.SparkCount.Value, ground);
                    GameSparks.Hit(position, normal, tint, hitSparks, flash);
                }
            }
            catch (Exception error)
            {
                gameSparks = false;
                GameSparks.Broken(error);
            }

            if (gameSparks && burnTime <= 0f)
            {
                // no glow on the ground afterwards, the game has none
                stuck = false;
            }

            bool evenLook = Visuals.SameForAllCalibers.Value || Visuals.VanillaLike;
            var shape = new HitShape.Hit
            {
                Position = ToNumerics(position),
                Normal = ToNumerics(normal),
                Direction = ToNumerics(direction),
                Color = new System.Numerics.Vector4(color, 1f),
                Ground = ground,
                Stuck = stuck,
                BurnTime = burnTime
            };

            ActiveHits.Add(new ActiveHit
            {
                StartTime = now,
                Position = position,
                Normal = normal,
                GameSparks = gameSparks,
                OnMetal = MetalLight.IsMetal(material),
                Color = tint,
                Strength = evenLook ? TracerSame.LightStrength(color) : 1f,
                Shape = shape
            });
        }

        private static HitShape.Ground GroundOf(MaterialType material)
        {
            switch (material)
            {
                case MaterialType.Water:
                case MaterialType.WaterPuddle:
                case MaterialType.Swamp:
                    return HitShape.Ground.Water;
                case MaterialType.Cardboard:
                case MaterialType.Chainfence:
                case MaterialType.Fabric:
                case MaterialType.GarbagePaper:
                case MaterialType.Glass:
                case MaterialType.GlassShattered:
                case MaterialType.GrassHigh:
                    return HitShape.Ground.Thin;
                case MaterialType.Asphalt:
                case MaterialType.Concrete:
                case MaterialType.GarbageMetal:
                case MaterialType.Grate:
                case MaterialType.Gravel:
                case MaterialType.MetalThin:
                case MaterialType.MetalThick:
                case MaterialType.MetalNoDecal:
                case MaterialType.Pebbles:
                case MaterialType.Stone:
                case MaterialType.Tile:
                case MaterialType.GenericHard:
                    return HitShape.Ground.Hard;
                default:
                    return HitShape.Ground.Soft;
            }
        }

        // ---------------------------------------------------------------- picture

        /// <summary>Every frame, after everything has moved.</summary>
        internal static void Tick()
        {
            if (ActiveHits.Count == 0 && SteelFlashes.Count == 0 && Glows.Count == 0)
            {
                if (_drawn || _litCount > 0)
                {
                    Clear();
                }

                return;
            }

            if (!HitsWanted)
            {
                ActiveHits.Clear();
            }

            if (!SteelWanted && !MetalLight.Replaced)
            {
                SteelFlashes.Clear();
            }

            if (!MetalLight.Replaced)
            {
                Glows.Clear();
            }

            if (ActiveHits.Count == 0 && SteelFlashes.Count == 0 && Glows.Count == 0)
            {
                Clear();
                return;
            }

            try
            {
                var camera = Camera.main;
                var game = FindTracersLight();

                if (camera == null)
                {
                    ActiveHits.Clear();
                    SteelFlashes.Clear();
                    Glows.Clear();
                    Clear();
                    return;
                }

                if (game == null)
                {
                    ActiveHits.Clear();
                }

                float now = Time.time;
                float glow = 1.5f;
                float metalShare = MetalLight.IntensityFor(Visuals.MetalLightPercent.Value);
                float core = Visuals.CoreBrightness.Value;
                var eye = camera.transform.position;
                Layers.Clear();

                for (int index = ActiveHits.Count - 1; index >= 0; index--)
                {
                    ActiveHit activeHit = ActiveHits[index];
                    float age = now - activeHit.StartTime;

                    if (age > HitShape.DurationOf(activeHit.Shape, glow))
                    {
                        ActiveHits.RemoveAt(index);
                        continue;
                    }

                    activeHit.DistanceSquared = (activeHit.Position - eye).sqrMagnitude;
                    ActiveHits[index] = activeHit;

                    if (activeHit.GameSparks)
                    {
                        if (activeHit.Shape.BurnTime > 0f)
                        {
                            HitShape.AddBurningPoint(activeHit.Shape, age, Mathf.Sqrt(activeHit.DistanceSquared),
                                Visuals.BurnBrightness.Value * .01f
                                * (activeHit.OnMetal ? Visuals.MetalLightPercent.Value * .01f : 1f), Layers);
                        }
                    }
                    else if (activeHit.Shape.BurnTime > 0f)
                    {
                        HitShape.AddBurningBullet(activeHit.Shape, age, Visuals.SparkCount.Value,
                            Mathf.Sqrt(activeHit.DistanceSquared), Visuals.BurnBrightness.Value * .01f, Layers);
                    }
                    else
                    {
                        HitShape.AddFlashAndSparks(activeHit.Shape, age, Visuals.SparkCount.Value, glow, core,
                            Mathf.Sqrt(activeHit.DistanceSquared), Visuals.HitFlashBrightness.Value * .01f, Layers);
                    }
                }

                for (int index = SteelFlashes.Count - 1; index >= 0; index--)
                {
                    if (now - SteelFlashes[index].Since >= HitShape.SteelLasts)
                    {
                        SteelFlashes.RemoveAt(index);
                    }
                }

                for (int index = Glows.Count - 1; index >= 0; index--)
                {
                    var metalGlow = Glows[index];

                    if (now - metalGlow.Since >= HitShape.MetalGlowLasts)
                    {
                        Glows.RemoveAt(index);
                    }
                    else
                    {
                        HitShape.AddMetalGlow(ToNumerics(metalGlow.Position), ToNumerics(metalGlow.Normal),
                            new System.Numerics.Vector3(metalGlow.Color.r, metalGlow.Color.g, metalGlow.Color.b),
                            now - metalGlow.Since, ToNumerics(eye), Visuals.MetalGlowPercent.Value * .01f, Layers);
                    }
                }

                PlaceLights(now, glow, metalShare);

                if (Layers.Count > 0 && game != null)
                {
                    Draw(camera, game);
                }
                else if (_drawn)
                {
                    _drawn = false;

                    if (_mesh != null)
                    {
                        _mesh.Clear();
                    }
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>
        /// A small light for the surface itself and one that only shines away from it: without costly shadows, no
        /// light on the other side of the wall.
        /// </summary>
        private static void PlaceLights(float now, float glow, float metalShare)
        {
            int usedLights = 0;
            float brightness = Visuals.HitLightBrightness.Value;
            var byDistance = new List<ActiveHit>(ActiveHits);

            if (byDistance.Count > 1)
            {
                byDistance.Sort(ByDistance);
            }

            foreach (ActiveHit activeHit in byDistance)
            {
                if (usedLights >= 4 || brightness <= 0f)
                {
                    break;
                }

                float intensity = (activeHit.Shape.BurnTime > 0f
                    ? Visuals.BurnLight.Value * .01f : 1f) * HitShape.LightOf(activeHit.Shape,
                    now - activeHit.StartTime, glow, Visuals.ImpactLight.Value * .01f) * brightness
                    * activeHit.Strength * (activeHit.OnMetal ? metalShare : 1f);

                if (intensity < .01f)
                {
                    continue;
                }

                // metal would mirror a light that close
                PlaceLightPair(usedLights++, activeHit.Position, activeHit.Normal, activeHit.Color, intensity,
                    Visuals.LightReach.Value * .75f, activeHit.OnMetal ? 0f : 1f);
            }

            // 2 and 1.5 m: as the game has it there
            for (int index = SteelFlashes.Count - 1, mostLights = usedLights + 4; index >= 0
                && usedLights < mostLights; index--)
            {
                bool isBright = SteelFlashes[index].Bright;
                float intensity = HitShape.SteelLight(now - SteelFlashes[index].Since) * (isBright
                    ? Visuals.SteelBrightness.Value : 2f) * metalShare;

                if (intensity >= .01f)
                {
                    PlaceLightPair(usedLights++, SteelFlashes[index].Position, SteelFlashes[index].Normal, SteelColor,
                        intensity, isBright ? Visuals.SteelReach.Value : 1.5f, 0f);
                }
            }

            for (int index = usedLights; index < _litCount && index < Pool.Count; index++)
            {
                if (Pool[index].Near != null)
                {
                    Pool[index].Near.enabled = false;
                }

                if (Pool[index].Out != null)
                {
                    Pool[index].Out.enabled = false;
                }
            }

            _litCount = usedLights;
        }

        private static void PlaceLightPair(int pairIndex, Vector3 position, Vector3 normal, Color color,
            float intensity, float reach, float surfaceShare)
        {
            var(surfaceLight, outwardLight) = GetLightPair(pairIndex);
            surfaceLight.transform.position = position + normal * .3f;
            surfaceLight.color = color;
            surfaceLight.range = Mathf.Min(1.4f, reach);
            surfaceLight.intensity = intensity * surfaceShare;

            // 0: only away from the surface
            surfaceLight.enabled = surfaceShare > 0f;
            outwardLight.transform.position = position + normal * .1f;
            outwardLight.transform.rotation = Quaternion.LookRotation(normal,
                Mathf.Abs(normal.y) > .9f ? Vector3.forward : Vector3.up);
            outwardLight.color = color;
            outwardLight.range = reach;
            outwardLight.intensity = intensity;
            outwardLight.enabled = true;
        }

        private static void Draw(Camera camera, TracersLight game)
        {
            var cameraPosition = camera.transform.position;
            var cameraUp = camera.transform.up;
            int pointCount = 0;
            int triangleCount = 0;

            if (_positions.Length < Layers.Count * TracerShape.PointsPerLayer)
            {
                int size = Layers.Count * 2;
                _positions = new System.Numerics.Vector3[size * TracerShape.PointsPerLayer];
                _textureCoordinates = new System.Numerics.Vector2[_positions.Length];
                _colors = new System.Numerics.Vector4[_positions.Length];
                _triangles = new int[size * TracerShape.CornersPerLayer];
            }

            foreach (var layer in Layers)
            {
                TracerShape.Add(layer, ToNumerics(cameraPosition), ToNumerics(cameraUp), _positions,
                    _textureCoordinates, _colors, _triangles, ref pointCount, ref triangleCount);
            }

            EnsureRoot();

            if (_meshRenderer == null)
            {
                var gameRenderer = game._tracersMF == null ? null : game._tracersMF.GetComponent<MeshRenderer>();

                if (gameRenderer == null)
                {
                    return;
                }

                _mesh = new Mesh
                {
                    name = ObjectName,
                    indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
                };

                _mesh.MarkDynamic();
                var holder = new GameObject("sparks");
                holder.transform.SetParent(_root.transform, false);
                holder.layer = game._tracersMF.gameObject.layer;
                holder.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _meshRenderer = holder.AddComponent<MeshRenderer>();
                _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _meshRenderer.receiveShadows = false;
                _meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                _meshRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }

            var currentRenderer = game._tracersMF.GetComponent<MeshRenderer>();

            if (currentRenderer != null)
            {
                _meshRenderer.sharedMaterial = currentRenderer.sharedMaterial;
            }

            _mesh.Clear();
            _drawn = triangleCount > 0;

            if (triangleCount == 0)
            {
                return;
            }

            _mesh.vertices = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector3, Vector3>(
                _positions.AsSpan(0, pointCount)).ToArray();
            _mesh.uv = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector2, Vector2>(
                _textureCoordinates.AsSpan(0, pointCount)).ToArray();
            _mesh.colors = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector4, Color>(
                _colors.AsSpan(0, pointCount)).ToArray();
            _mesh.triangles = _triangles.AsSpan(0, triangleCount).ToArray();
        }

        private static void Clear()
        {
            _drawn = false;

            if (_mesh != null)
            {
                _mesh.Clear();
            }

            for (int index = 0; index < _litCount && index < Pool.Count; index++)
            {
                if (Pool[index].Near != null)
                {
                    Pool[index].Near.enabled = false;
                }

                if (Pool[index].Out != null)
                {
                    Pool[index].Out.enabled = false;
                }
            }

            _litCount = 0;
        }

        /// <summary>The raid is over, see TracerGlow.</summary>
        internal static void RemoveAll()
        {
            ActiveHits.Clear();
            SteelFlashes.Clear();
            Glows.Clear();
            Clear();
            Pool.Clear();

            if (_mesh != null)
            {
                UnityEngine.Object.Destroy(_mesh);
            }

            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            _mesh = null;
            _root = null;
            _meshRenderer = null;
        }

        private static void EnsureRoot()
        {
            if (_root != null)
            {
                return;
            }

            Pool.Clear();
            _meshRenderer = null;
            _root = new GameObject(ObjectName);
            UnityEngine.Object.DontDestroyOnLoad(_root);
        }

        private static (Light, Light) GetLightPair(int index)
        {
            EnsureRoot();
            Light CreateLight(LightType type)
            {
                var holder = new GameObject("lamp");
                holder.transform.SetParent(_root.transform, false);
                var light = holder.AddComponent<Light>();
                light.type = type;
                light.shadows = LightShadows.None;
                light.bounceIntensity = 0f;
                light.enabled = false;

                if (type == LightType.Spot)
                {
                    light.spotAngle = 165f;
                    light.innerSpotAngle = 100f;
                }

                return light;
            }

            while (Pool.Count <= index)
            {
                Pool.Add((CreateLight(LightType.Point), CreateLight(LightType.Spot)));
            }

            return Pool[index];
        }

        private static TracersLight FindTracersLight()
        {
            if (_game != null)
            {
                return _game;
            }

            if (Time.unscaledTime < _nextSearch)
            {
                return null;
            }

            _nextSearch = Time.unscaledTime + 2f;
            return _game = UnityEngine.Object.FindFirstObjectByType<TracersLight>();
        }

        private static System.Numerics.Vector3 ToNumerics(Vector3 vector) =>
            new System.Numerics.Vector3(vector.x, vector.y, vector.z);

        private static void Failed(Exception error)
        {
            if (++_errors <= 5)
            {
                Plugin.Log.LogError($"Tracer hit: {error}");
            }

            if (_errors >= 5)
            {
                ActiveHits.Clear();
                SteelFlashes.Clear();
                Glows.Clear();

                try
                {
                    Clear();
                }
                catch (Exception)
                {
                }
            }
        }
    }
}
