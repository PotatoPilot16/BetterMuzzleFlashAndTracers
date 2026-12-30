using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace DynamicLights
{
    /// <summary>
    /// With ray tracing on, TraceSix takes the map out of the shadows of the game, because its rays draw those of
    /// the sun. That holds for every light, so flashes and tracers would shine through walls. While one of ours
    /// is lit, the parts of the map within its reach cast shadows again, and right after that they are given back
    /// to TraceSix. Nothing of TraceSix is changed: its list of what it took out is only read, by name (1.1.0 and
    /// 2.0.1 have the same names).
    /// </summary>
    internal static class Walls
    {
        // m; spare: doors that have moved since
        private const float CellSize = 16f;
        private const float Margin = 1.5f;
        private static FieldInfo _partsField;
        private static FieldInfo _originalModesField;
        private static FieldInfo _methodsField;
        private static FieldInfo _takenCountField;
        private static FieldInfo _listedField;
        private static FieldInfo _generationField;
        private static List<Renderer> _parts;
        private static List<ShadowCastingMode> _originalModes;
        private static List<byte> _methods;
        private static readonly Dictionary<long, List<int>> Cells = new Dictionary<long, List<int>>();
        private static readonly List<int> LargeParts = new List<int>();
        private static readonly List<int> HeldParts = new List<int>();
        private static readonly List<Light> LitLights = new List<Light>();
        private static Bounds[] _partBounds = Array.Empty<Bounds>();
        private static int[] _neededInFrame = Array.Empty<int>();
        private static bool[] _isHeld = Array.Empty<bool>();
        private static bool _connected;
        private static bool _broken;
        private static bool _ready;
        private static bool _logged;
        private static int _generation;
        private static int _partCount;
        private static int _nextPart;
        private static int _frame;
        private static int _mostHeld;
        private static int _litPictures;
        private static int _picturesTakenOut;
        private static double _worstMilliseconds;

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_broken || !Others.TraceSix)
            {
                return;
            }

            try
            {
                if (!_connected)
                {
                    Connect();
                }

                if (!_broken)
                {
                    ListParts();
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        private static void Connect()
        {
            _connected = true;
            var worldType = AccessTools.TypeByName("TraceSix.Source.GiSunWorld");
            FieldInfo FindField(string name) => (worldType == null ? null : AccessTools.Field(worldType, name))
                ?? throw new MissingFieldException("GiSunWorld", name);
            _partsField = FindField("_rs");
            _originalModesField = FindField("_was");
            _methodsField = FindField("_how");
            _takenCountField = FindField("_at");
            _listedField = FindField("_listed");
            _generationField = FindField("_gen");
            _parts = _partsField.GetValue(null) as List<Renderer>;
            _originalModes = _originalModesField.GetValue(null) as List<ShadowCastingMode>;
            _methods = _methodsField.GetValue(null) as List<byte>;

            if (_parts == null || _originalModes == null || _methods == null)
            {
                throw new InvalidCastException("GiSunWorld has other lists");
            }

            Game.BeforePicture(BeforePicture);
        }

        /// <summary>Where everything is that TraceSix took out, once for each of its lists, 2 ms a frame.</summary>
        private static void ListParts()
        {
            if (!(bool)_listedField.GetValue(null))
            {
                ForgetParts();
                return;
            }

            int generation = (int)_generationField.GetValue(null);

            if (generation != _generation || _parts.Count != _partCount)
            {
                ForgetParts();
                _generation = generation;
                _partCount = _parts.Count;
                _partBounds = new Bounds[_partCount];
                _neededInFrame = new int[_partCount];
                _isHeld = new bool[_partCount];
            }

            if (_ready || _partCount == 0)
            {
                return;
            }

            long startTicks = Stopwatch.GetTimestamp();
            long endTicks = startTicks + Stopwatch.Frequency / 500;

            for (; _nextPart < _partCount; _nextPart++)
            {
                if ((_nextPart & 31) == 0 && Stopwatch.GetTimestamp() > endTicks)
                {
                    return;
                }

                var renderer = _parts[_nextPart];

                if (renderer == null)
                {
                    continue;
                }

                var bounds = renderer.bounds;
                bounds.Expand(Margin * 2f);
                _partBounds[_nextPart] = bounds;
                int minX = CellOf(bounds.min.x);
                int maxX = CellOf(bounds.max.x);
                int minZ = CellOf(bounds.min.z);
                int maxZ = CellOf(bounds.max.z);

                if ((long)(maxX - minX + 1) * (maxZ - minZ + 1) > 64)
                {
                    LargeParts.Add(_nextPart);
                    continue;
                }

                for (int x = minX; x <= maxX; x++)
                {
                    for (int z = minZ; z <= maxZ; z++)
                    {
                        long cellKey = CellKey(x, z);

                        if (!Cells.TryGetValue(cellKey, out var cell))
                        {
                            Cells[cellKey] = cell = new List<int>();
                        }

                        cell.Add(_nextPart);
                    }
                }
            }

            _ready = true;
            Plugin.Log.LogInfo(
                $"TraceSix: {_partCount} parts of the map listed, they stop our light again while it shines");
        }

        private static int CellOf(float coordinate) => Mathf.FloorToInt(coordinate / CellSize);

        private static long CellKey(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>After everything has moved, before the shadows are drawn.</summary>
        private static void BeforePicture()
        {
            if (_broken || !_ready)
            {
                return;
            }

            try
            {
                LitLights.Clear();

                if (Plugin.On.Value && Plugin.TraceSixWalls.Value)
                {
                    MuzzleGlow.AddLitLights(LitLights);
                    Shadows.AddLitLights(LitLights);
                }

                if (LitLights.Count == 0 && HeldParts.Count == 0)
                {
                    return;
                }

                long startTicks = Stopwatch.GetTimestamp();
                int takenCount = Mathf.Min((int)_takenCountField.GetValue(null), Mathf.Min(_parts.Count, _partCount));

                // only the first ones are out: TraceSix takes and gives back in order
                _frame++;

                foreach (var light in LitLights)
                {
                    var position = light.transform.position;
                    float reach = light.range;

                    for (int x = CellOf(position.x - reach), maxX = CellOf(position.x + reach); x <= maxX; x++)
                    {
                        for (int z = CellOf(position.z - reach), maxZ = CellOf(position.z + reach); z <= maxZ; z++)
                        {
                            if (Cells.TryGetValue(CellKey(x, z), out var cell))
                            {
                                MarkNeeded(cell, position, reach * reach, takenCount);
                            }
                        }
                    }

                    MarkNeeded(LargeParts, position, reach * reach, takenCount);
                }

                for (int index = HeldParts.Count - 1; index >= 0; index--)
                {
                    int part = HeldParts[index];
                    bool stillNeeded = _neededInFrame[part] == _frame;

                    if (stillNeeded || part < takenCount)
                    {
                        SetCasting(part, stillNeeded);
                    }

                    // given back by TraceSix meanwhile: stays as it is
                    if (!stillNeeded)
                    {
                        _isHeld[part] = false;
                        HeldParts.RemoveAt(index);
                    }
                }

                if (LitLights.Count == 0)
                {
                    return;
                }

                double milliseconds = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
                _worstMilliseconds = Math.Max(_worstMilliseconds, milliseconds);
                _mostHeld = Math.Max(_mostHeld, HeldParts.Count);
                _litPictures++;

                if (!_logged && HeldParts.Count > 0)
                {
                    _logged = true;
                    Plugin.Log.LogInfo(
                        $"TraceSix: {HeldParts.Count} parts of the map cast shadows "
                        + $"for {LitLights.Count} of our lights, "
                        + $"{takenCount} of {_partCount} are taken out, "
                        + FormattableString.Invariant($"{milliseconds:0.00} ms"));
                }

                if (takenCount > 0)
                {
                    _picturesTakenOut++;
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        private static void MarkNeeded(List<int> parts, Vector3 position, float reachSquared, int takenCount)
        {
            foreach (int part in parts)
            {
                if (part >= takenCount || _neededInFrame[part] == _frame || _methods[part] == 0
                    || _partBounds[part].SqrDistance(position) > reachSquared)
                {
                    continue;
                }

                _neededInFrame[part] = _frame;

                if (!_isHeld[part])
                {
                    _isHeld[part] = true;
                    HeldParts.Add(part);
                }
            }
        }

        private static void SetCasting(int part, bool enable)
        {
            var renderer = _parts[part];

            if (renderer == null)
            {
                return;
            }

            // a model that is only there for its shadow
            if (_methods[part] == 2)
            {
                if (renderer.forceRenderingOff == enable)
                {
                    renderer.forceRenderingOff = !enable;
                }
            }
            else if (_methods[part] == 1)
            {
                var wantedMode = enable ? _originalModes[part] : ShadowCastingMode.Off;

                if (renderer.shadowCastingMode != wantedMode)
                {
                    renderer.shadowCastingMode = wantedMode;
                }
            }
        }

        private static void ForgetParts()
        {
            if (_litPictures > 0)
            {
                Plugin.Log.LogInfo(
                    $"TraceSix: {_litPictures} pictures with our light, "
                    + $"{_picturesTakenOut} of them while the map was taken out, "
                    + $"up to {_mostHeld} parts of the map at once, "
                    + FormattableString.Invariant($"at worst {_worstMilliseconds:0.00} ms"));
            }

            Cells.Clear();
            LargeParts.Clear();
            HeldParts.Clear();
            _ready = false;
            _nextPart = _partCount = _mostHeld = _litPictures = _picturesTakenOut = 0;
            _logged = false;
            _worstMilliseconds = 0;
        }

        private static void Failed(Exception error)
        {
            _broken = true;
            Plugin.Log.LogWarning(
                $"TraceSix: flashes and tracers shine through walls while its ray tracing is on: {error}");

            try
            {
                int takenCount = _takenCountField == null || _parts == null
                    ? 0 : Mathf.Min((int)_takenCountField.GetValue(null), _parts.Count);

                foreach (int part in HeldParts)
                {
                    if (part < takenCount)
                    {
                        SetCasting(part, false);
                    }
                }
            }
            catch (Exception)
            {
            }

            HeldParts.Clear();
        }
    }
}
