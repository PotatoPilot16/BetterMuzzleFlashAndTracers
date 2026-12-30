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
    /// The game keeps a list of the tracers in this picture (TracersLight.TracerInfos) and draws a streak for
    /// each. This adds a halo and a core to the drawing, and puts lights along the path. It works from the list
    /// alone.
    /// </summary>
    internal static class TracerGlow
    {
        private struct Path
        {
            public Vector3 Front;
            public Vector3 Direction;
            public Color Color;
            public float Length;
            public float Distance;
            public float Strength;
        }

        private static bool _working;
        private static bool _firstLogged;
        private static int _errors;
        private static int _lastFrame = -10;
        private static int _mask;
        private static int _litCount;
        private static int _mostAtOnce;
        private static int _pictures;
        private static long _cost;
        private static long _worstCost;
        private static readonly List<Path> Paths = new List<Path>();
        private static readonly List<Light> Pool = new List<Light>();
        private static GameObject _root;

        private static readonly Comparison<Path> ByDistance = (first, second) =>
            first.Distance.CompareTo(second.Distance);

        /// <summary>
        /// After the game has drawn its tracers. Can run twice in a picture: the list is always left as it was
        /// found.
        /// </summary>
        public static void AfterTracersDrawn(TracersLight __instance)
        {
            if (_working || _errors >= 5)
            {
                return;
            }

            _working = true;

            try
            {
                var list = __instance.Tracers();
                int tracerCount = list == null ? 0 : list.Count;
                Layers.Clear();

                if (tracerCount == 0 || !Plugin.On.Value || !Visuals.On.Value)
                {
                    SwitchOffFrom(0);
                    return;
                }

                long startTicks = Stopwatch.GetTimestamp();
                _lastFrame = Time.frameCount;

                if (!_firstLogged)
                {
                    LogFirstTracer(__instance);
                }

                if (Visuals.TracersGiveLight.Value)
                {
                    PlaceLights(__instance, list, tracerCount);
                }
                else
                {
                    SwitchOffFrom(0);
                }

                if (Visuals.RoundShape.Value || Visuals.LikeTheGame)
                {
                    BuildLayers(__instance, list, tracerCount);
                }
                else if (Visuals.BrighterGlow.Value)
                {
                    DrawWithGlow(__instance, list, tracerCount);
                }

                long ticks = Stopwatch.GetTimestamp() - startTicks;
                _cost += ticks;
                _worstCost = Math.Max(_worstCost, ticks);
                _pictures++;
                _mostAtOnce = Math.Max(_mostAtOnce, tracerCount);
            }
            catch (Exception error)
            {
                if (++_errors <= 5)
                {
                    Plugin.Log.LogError(error);
                }

                try
                {
                    SwitchOffFrom(0);
                }
                catch (Exception)
                {
                }
            }
            finally
            {
                _working = false;
            }
        }

        public static void AfterTracersCleared()
        {
            if (!_working)
            {
                SwitchOffFrom(0);
                Layers.Clear();
                OwnTracers.Clear();
            }
        }

        /// <summary>
        /// The raid may end while a tracer flies: then nobody draws any more and the lights have to go out.
        /// </summary>
        internal static void CheckIdle()
        {
            if (Time.frameCount > _lastFrame + 2)
            {
                if (_litCount > 0)
                {
                    SwitchOffFrom(0);
                }

                if (Layers.Count > 0)
                {
                    Layers.Clear();
                }
            }

            // a while without tracers
            if (_pictures > 0 && Time.frameCount > _lastFrame + 3000)
            {
                double milliseconds = 1000.0 / Stopwatch.Frequency;
                double average = _cost * milliseconds / _pictures;
                double worst = _worstCost * milliseconds;
                Plugin.Log.LogDebug(
                    FormattableString.Invariant($"{_pictures} pictures with tracers, up to {_mostAtOnce} at once: ")
                    + FormattableString.Invariant($"{average:0.00} ms each, worst {worst:0.0} ms ")
                    + "(without the work of the graphics card)");
                _pictures = _mostAtOnce = 0;
                _cost = _worstCost = 0;
            }
        }

        // ---------------------------------------------------------------- light

        private static void PlaceLights(TracersLight game, GameList list, int tracerCount)
        {
            var camera = Camera.main;

            if (camera == null)
            {
                SwitchOffFrom(0);
                return;
            }

            var eye = camera.transform.position;
            float range = Visuals.LightRange.Value;
            float deltaTime = Mathf.Min(Time.deltaTime, .1f);
            Paths.Clear();

            for (int index = 0; index < tracerCount; index++)
            {
                var tracer = list[index];
                var color = tracer.CurrentTracerColor;
                bool sameLook = (Visuals.SameForAllCalibers.Value || Visuals.LikeTheGame)
                    && IsBullet(tracer, index, game);

                if (sameLook)
                {
                    color = EvenColor(color);
                }

                float brightest = Mathf.Max(color.r, Mathf.Max(color.g, color.b));

                if (brightest <= 0f || color.a <= .01f)
                {
                    continue;
                }

                bool grenade = tracer.BackCurrentTracerColor.a <= 0f;
                float speed = tracer.Speed / Mathf.Max(1e-5f,
                    grenade ? game._grenadeSpeedModifier : game._speedModifier);
                var path = new Path
                {
                    Front = tracer.PositionShift,
                    Direction = tracer.Direction,
                    Color = new Color(color.r / brightest, color.g / brightest, color.b / brightest),
                    Strength = Mathf.Clamp01(color.a) * (sameLook
                    ? TracerSame.LightStrength(new System.Numerics.Vector3(color.r, color.g, color.b)) : 1f)
                };

                path.Length = grenade ? 1f : Mathf.Min(60f, Mathf.Max(Visuals.LitPathLength.Value, speed * deltaTime));
                float nearestPoint = Mathf.Clamp(Vector3.Dot(path.Front - eye, path.Direction), 0f, path.Length);
                path.Distance = (path.Front - path.Direction * nearestPoint - eye).magnitude;

                if (path.Distance < range)
                {
                    // from the nearest point of the path
                    Paths.Add(path);
                }
            }

            if (Paths.Count > 1)
            {
                Paths.Sort(ByDistance);
            }

            int usedLights = 0;
            int litTracers = Math.Min(Paths.Count, Visuals.MostLitTracers.Value);
            float reach = Visuals.LightReach.Value;

            for (int index = 0; index < litTracers; index++)
            {
                var path = Paths[index];

                // Not back through a wall it came around or bounced off.
                if (Physics.Raycast(path.Front - path.Direction * .05f, -path.Direction, out var hit, path.Length,
                    SolidLayers, QueryTriggerInteraction.Ignore))
                {
                    path.Length = Mathf.Max(.2f, hit.distance);
                }

                int lightCount = Mathf.Clamp(Mathf.CeilToInt(path.Length / (reach * .3f)), 1,
                    Visuals.LightsPerTracer.Value);
                float step = path.Length / lightCount;

                // the closer together, the weaker each: the path stays as bright
                float intensity = Visuals.LightBrightness.Value * path.Strength * Mathf.Clamp(step / (reach * .5f), .3f,
                    1f);

                for (int lightOnPath = 0; lightOnPath < lightCount; lightOnPath++)
                {
                    var light = GetLight(usedLights++);
                    var position = path.Front - path.Direction * (step * (lightOnPath + .5f));
                    float share = KeepOffSurface(ref position, path.Direction);
                    light.transform.position = position;
                    light.color = path.Color;
                    light.range = reach;
                    light.intensity = intensity * (1f - .5f * lightOnPath / lightCount) * share;

                    if (!light.enabled)
                    {
                        light.enabled = true;
                    }
                }
            }

            SwitchOffFrom(usedLights);
        }

        /// <summary>A bullet, not a flare or a splinter.</summary>
        private static bool IsBullet(TracersLight.TracerInfo tracer, int index, TracersLight game)
        {
            var color = tracer.CurrentTracerColor;
            return tracer.BackCurrentTracerColor.a > 0f && TracerSame.IsBulletColor(
                new System.Numerics.Vector3(color.r, color.g, color.b))
                && TracerKind.KindAt(index, tracer.Speed / Mathf.Max(1e-5f, game._speedModifier), tracer.PositionShift,
                out _) != TracerKind.Kind.Flare;
        }

        private static Color EvenColor(Color color)
        {
            var evened = TracerSame.EvenColor(new System.Numerics.Vector3(color.r, color.g, color.b),
                Visuals.BrighterGlow.Value ? Visuals.CoreBrightness.Value : 0f);
            return new Color(evened.X, evened.Y, evened.Z, color.a);
        }

        private static int SolidLayers => _mask != 0 ? _mask : _mask = LayerMask.GetMask("HighPolyCollider", "Terrain");

        /// <summary>
        /// A light a few cm from what the bullet is about to hit makes a white spot that hides the sparks. It is
        /// kept half a meter away, and on metal it is turned down like the light of the hit itself. Returns the
        /// share of the intensity.
        /// </summary>
        private static float KeepOffSurface(ref Vector3 position, Vector3 direction)
        {
            if (!Physics.Raycast(position, direction, out var hit, 1.5f, SolidLayers, QueryTriggerInteraction.Ignore))
            {
                return 1f;
            }

            float height = -Vector3.Dot(direction, hit.normal) * hit.distance;

            if (height < .5f)
            {
                position += hit.normal * (.5f - Mathf.Max(0f, height));
            }

            var collider = hit.collider.GetComponentInParent<EFT.Ballistics.BallisticCollider>();
            return collider != null && MetalLight.IsMetal(collider.TypeOfMaterial)
                ? MetalLight.IntensityFor(Visuals.MetalLightPercent.Value) * Mathf.Clamp(height / 1.5f, .33f, 1f) : 1f;
        }

        internal const string RootName = "Dynamic tracer light";

        /// <summary>
        /// The raid is over. A mod that lists all lights at the start of the next raid must not take ours for
        /// lamps of the map.
        /// </summary>
        internal static void RemoveLights()
        {
            SwitchOffFrom(0);
            Pool.Clear();

            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            _root = null;
        }

        private static Light GetLight(int index)
        {
            if (_root == null)
            {
                Pool.Clear();
                _root = new GameObject(RootName);
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            while (Pool.Count <= index)
            {
                var holder = new GameObject("lamp");
                holder.transform.SetParent(_root.transform, false);
                var light = holder.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.bounceIntensity = 0f;
                light.enabled = false;
                Pool.Add(light);
            }

            return Pool[index];
        }

        /// <summary>All lights from this one on go out.</summary>
        private static void SwitchOffFrom(int from)
        {
            for (int index = from; index < _litCount && index < Pool.Count; index++)
            {
                var light = Pool[index];

                if (light != null)
                {
                    light.enabled = false;
                }
            }

            _litCount = from;
        }

        // ---------------------------------------------------------------- glow

        private static void DrawWithGlow(TracersLight game, GameList list, int tracerCount)
        {
            float core = Visuals.CoreBrightness.Value;
            float halo = Visuals.HaloStrength.Value * .01f;
            float haloWidth = Visuals.HaloWidth.Value;

            if (core <= 0f && halo <= 0f)
            {
                return;
            }

            try
            {
                for (int index = 0; index < tracerCount; index++)
                {
                    var tracer = list[index];
                    Color color = tracer.CurrentTracerColor;
                    Color backColor = tracer.BackCurrentTracerColor;

                    if (halo > 0f)
                    {
                        var haloColor = color;
                        haloColor.a *= halo;
                        var haloBack = backColor;
                        haloBack.a *= halo * .3f;
                        list.Add(new TracersLight.TracerInfo(tracer.PositionShift, tracer.Direction, haloColor,
                            haloBack, tracer.SizePercent * haloWidth, tracer.Speed));
                    }

                    if (core > 0f)
                    {
                        float brightest = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
                        var coreColor = Color.Lerp(color, new Color(brightest, brightest, brightest, color.a), .6f);
                        coreColor.r *= core;
                        coreColor.g *= core;
                        coreColor.b *= core;
                        coreColor.a = color.a;
                        var coreBack = coreColor;
                        coreBack.a = backColor.a * .5f;
                        list.Add(new TracersLight.TracerInfo(tracer.PositionShift, tracer.Direction, coreColor,
                            coreBack, tracer.SizePercent * .5f, tracer.Speed * .6f));
                    }
                }

                game.UpdateTracers();
            }
            finally
            {
                for (int index = list.Count - 1; index >= tracerCount; index--)
                {
                    list.RemoveAt(index);
                }
            }
        }

        // ---------------------------------------------------------------- shape

        private static readonly List<TracerShape.Layer> Layers = new List<TracerShape.Layer>();
        private static TracersLight _game;
        private static bool _hooked;
        private static int _lastBeforePicture = -10;

        private struct OwnTracer
        {
            public int FirstLayer;
            public int EndLayer;
            public float Length;
        }

        private static readonly List<OwnTracer> OwnTracers = new List<OwnTracer>();
        private static bool _muzzleLost;
        private static System.Numerics.Vector3[] _positions = Array.Empty<System.Numerics.Vector3>();
        private static System.Numerics.Vector2[] _textureCoordinates;
        private static System.Numerics.Vector4[] _colors;
        private static int[] _triangles;

        /// <summary>
        /// One round streak that faces the camera in place of the game's two crossed sheets, which look like a
        /// plus sign from the front.
        /// </summary>
        private static void BuildLayers(TracersLight game, GameList list, int tracerCount)
        {
            bool glow = Visuals.BrighterGlow.Value;
            float core = glow ? Visuals.CoreBrightness.Value : 0f;
            float halo = glow ? Visuals.HaloStrength.Value * .01f : 0f;
            float haloWidth = Visuals.HaloWidth.Value;
            _game = game;
            var camera = Camera.main;
            bool likeTheGame = Visuals.LikeTheGame;
            bool sameLook = Visuals.SameForAllCalibers.Value && !likeTheGame;

            if (sameLook)
            {
                TracerSame.LearnWidths(time => game._sizeTimeCurve.Evaluate(time));
            }

            OwnTracers.Clear();

            for (int index = 0; index < tracerCount; index++)
            {
                int firstLayer = Layers.Count;
                float drawnLength = 0f;
                var tracer = list[index];
                var tracerColor = tracer.CurrentTracerColor;

                if (tracer.SizePercent <= 0f || tracerColor.a <= .003f)
                {
                    continue;
                }

                var tracerPosition = tracer.PositionShift;
                var tracerDirection = tracer.Direction;

                if (tracerDirection.sqrMagnitude < .5f)
                {
                    continue;
                }

                float size = tracer.SizePercent;
                float length = tracer.Speed;
                float speedModifier = game._speedModifier;
                float speed = length / Mathf.Max(1e-5f, speedModifier);
                bool bullet = IsBullet(tracer, index, game);

                if (sameLook && bullet)
                {
                    size = TracerSame.EvenWidth(size, speed);
                    length = Mathf.Max(length, TracerSame.ReferenceSpeed * speedModifier);
                    tracerColor = EvenColor(tracerColor);
                }

                var position = new System.Numerics.Vector3(tracerPosition.x, tracerPosition.y, tracerPosition.z);
                var direction = new System.Numerics.Vector3(tracerDirection.x, tracerDirection.y, tracerDirection.z);
                var color = new System.Numerics.Vector4(tracerColor.r, tracerColor.g, tracerColor.b, tracerColor.a);

                if (likeTheGame)
                {
                    var backColor = tracer.BackCurrentTracerColor;
                    drawnLength = length;
                    Layers.AddRange(TracerLayers.VanillaStreak(position, direction, color,
                        new System.Numerics.Vector4(backColor.r, backColor.g, backColor.b, backColor.a), size, length));
                }
                else if (bullet && Visuals.RifleLaser.Value
                    && TracerKind.KindAt(index, speed, tracerPosition, out float flown) == TracerKind.Kind.Rifle)
                {
                    // not back into the gun
                    float lineLength = Mathf.Min(length * Visuals.LaserLength.Value, Mathf.Max(flown, .2f));

                    // your own shots: the end stays away from the eye, or it would fill the sight
                    if (camera != null)
                    {
                        var fromCamera = tracerPosition - camera.transform.position;
                        float distance = fromCamera.magnitude;
                        float flyingAway = Mathf.InverseLerp(.9f, .99f,
                            Vector3.Dot(fromCamera, tracerDirection) / Mathf.Max(.1f, distance));
                        lineLength = Mathf.Lerp(lineLength, Mathf.Min(lineLength, Mathf.Max(distance * .5f, .2f)),
                            flyingAway);
                    }

                    if (Physics.Raycast(tracerPosition - tracerDirection * .05f, -tracerDirection, out var hit,
                        lineLength, SolidLayers, QueryTriggerInteraction.Ignore))
                    {
                        // not through a wall it bounced off
                        lineLength = Mathf.Max(.2f, hit.distance);
                    }

                    drawnLength = lineLength;
                    Layers.AddRange(TracerLayers.Laser(position, direction, color, size, lineLength, core, halo,
                        haloWidth, Visuals.LaserThickness.Value * .01f, Visuals.LaserBrightness.Value));
                }
                else
                {
                    drawnLength = length;
                    Layers.AddRange(TracerLayers.PistolStreak(position, direction, color, size, length, core, halo,
                        haloWidth));
                }

                if (bullet && TracerKind.IsOwnShot(index))
                {
                    OwnTracers.Add(new OwnTracer { FirstLayer = firstLayer, EndLayer = Layers.Count,
                        Length = drawnLength });
                }
            }

            // The camera moves after this. So the shape turns to it right before the picture is made, and here
            // only if that does not work.
            if (!_hooked)
            {
                _hooked = true;

                try
                {
                    Game.BeforePicture(BeforePicture);
                }
                catch (Exception error)
                {
                    Plugin.Log.LogWarning($"Tracers face the camera of the picture before: {error.Message}");
                }
            }

            if (Time.frameCount > _lastBeforePicture + 2)
            {
                BuildMesh();
            }
        }

        private static void BeforePicture()
        {
            _lastBeforePicture = Time.frameCount;

            if (Layers.Count == 0 || _errors >= 5)
            {
                return;
            }

            try
            {
                long since = Stopwatch.GetTimestamp();
                BuildMesh();
                _cost += Stopwatch.GetTimestamp() - since;
            }
            catch (Exception error)
            {
                if (++_errors <= 5)
                {
                    Plugin.Log.LogError(error);
                }
            }
        }

        /// <summary>Right before the picture, when gun and camera are where they will be seen.</summary>
        private static void AttachOwnTracers()
        {
            if (OwnTracers.Count == 0 || _muzzleLost)
            {
                return;
            }

            try
            {
                var world = Comfort.Common.Singleton<EFT.GameWorld>.Instantiated
                    ? Comfort.Common.Singleton<EFT.GameWorld>.Instance : null;
                var player = world == null ? null : world.MainPlayer;

                if (player == null)
                {
                    return;
                }

                var port = player.HandsController?.TryCast<EFT.Player.FirearmController>()?.CurrentFireport;

                if (port == null || port.Original == null)
                {
                    return;
                }

                var portPosition = port.position;
                var muzzle = new System.Numerics.Vector3(portPosition.x, portPosition.y, portPosition.z);

                foreach (OwnTracer ownTracer in OwnTracers)
                {
                    if (ownTracer.EndLayer > Layers.Count || ownTracer.FirstLayer >= ownTracer.EndLayer
                        || ownTracer.Length <= 0f)
                    {
                        continue;
                    }

                    var direction = Layers[ownTracer.FirstLayer].Direction;
                    float length = ownTracer.Length;

                    if (!TracerLayers.AttachToMuzzle(Layers[ownTracer.FirstLayer].Position, muzzle, ref direction,
                        ref length))
                    {
                        continue;
                    }

                    for (int index = ownTracer.FirstLayer; index < ownTracer.EndLayer; index++)
                    {
                        var layer = Layers[index];
                        layer.Direction = direction;
                        layer.Length *= length / ownTracer.Length;
                        Layers[index] = layer;
                    }
                }

                // once for each picture
                OwnTracers.Clear();
            }
            catch (Exception error)
            {
                _muzzleLost = true;
                Plugin.Log.LogError($"Muzzle not found, own tracers end where the shot was fired: {error}");
            }
        }

        private static void BuildMesh()
        {
            AttachOwnTracers();
            var camera = Camera.main;

            if (camera == null || _game == null || _game._tracersMF == null)
            {
                return;
            }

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

            var eye = new System.Numerics.Vector3(cameraPosition.x, cameraPosition.y, cameraPosition.z);
            var up = new System.Numerics.Vector3(cameraUp.x, cameraUp.y, cameraUp.z);

            foreach (var layer in Layers)
            {
                TracerShape.Add(layer, eye, up, _positions, _textureCoordinates, _colors, _triangles, ref pointCount,
                    ref triangleCount);
            }

            var mesh = _game._tracersMF.mesh;
            mesh.Clear();

            if (triangleCount == 0)
            {
                return;
            }

            mesh.vertices = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector3, Vector3>(
                _positions.AsSpan(0, pointCount)).ToArray();
            mesh.uv = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector2, Vector2>(
                _textureCoordinates.AsSpan(0, pointCount)).ToArray();
            mesh.colors = System.Runtime.InteropServices.MemoryMarshal.Cast<System.Numerics.Vector4, Color>(
                _colors.AsSpan(0, pointCount)).ToArray();
            mesh.triangles = _triangles.AsSpan(0, triangleCount).ToArray();
        }

        private static void LogFirstTracer(TracersLight game)
        {
            _firstLogged = true;
            var meshRenderer = game._tracersMF == null ? null : game._tracersMF.GetComponent<MeshRenderer>();
            var material = meshRenderer == null ? null : meshRenderer.sharedMaterial;
            string materialName = material == null
                ? "no material"
                : material.shader?.name + ", queue " + material.renderQueue;
            string cameraPath = Camera.main == null ? "missing" : Camera.main.actualRenderingPath.ToString();
            Plugin.Log.LogDebug(
                $"First tracer. Drawn with {materialName}, on for {game._maxFlyingTime} s, "
                + $"width {DescribeCurve(game._sizeTimeCurve)}, strength {DescribeCurve(game._colorAlphaCurve)}; "
                + $"camera {cameraPath}");
        }

        /// <summary>A few values along the curve, for the log.</summary>
        private static string DescribeCurve(AnimationCurve curve)
        {
            if (curve == null)
            {
                return "none";
            }

            var values = new List<string>();

            foreach (float time in new[] { 0f, .05f, .2f, .5f, 1f })
            {
                float value = curve.Evaluate(time);
                values.Add(value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
            }

            return string.Join(" ", values);
        }
    }
}
