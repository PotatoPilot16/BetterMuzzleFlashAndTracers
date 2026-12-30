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
    /// With ray tracing on, TraceSix takes the map out of the shadows of the game, because its rays draw those of the sun. That holds for every light, so flashes and tracers would shine
    /// through walls. While one of ours is lit, the parts of the map within its reach cast shadows again, and right after that they are given back to TraceSix. Nothing of TraceSix is
    /// changed: its list of what it took out is only read, by name (1.1.0 and 2.0.1 have the same names).
    /// </summary>
    internal static class Walls
    {
        private const float Cell = 16f, Spare = 1.5f; // m; spare: doors that have moved since
        private static FieldInfo _fParts, _fWas, _fHow, _fOut, _fListed, _fGen;
        private static List<Renderer> _parts; private static List<ShadowCastingMode> _was; private static List<byte> _how;
        private static readonly Dictionary<long, List<int>> Cells = new Dictionary<long, List<int>>(); private static readonly List<int> Large = new List<int>(), Held = new List<int>(); private static readonly List<Light> Lit = new List<Light>();
        private static Bounds[] _box = Array.Empty<Bounds>(); private static int[] _need = Array.Empty<int>(); private static bool[] _held = Array.Empty<bool>();
        private static bool _asked, _broken, _ready, _told; private static int _gen, _count, _at, _frame, _most, _flashes, _out; private static double _worst;

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_broken || !Others.TraceSix) return;
            try { if (!_asked) Ask(); if (!_broken) List(); } catch (Exception e) { Failed(e); }
        }

        private static void Ask()
        {
            _asked = true; var t = AccessTools.TypeByName("TraceSix.Source.GiSunWorld"); FieldInfo F(string name) => (t == null ? null : AccessTools.Field(t, name)) ?? throw new MissingFieldException("GiSunWorld", name);
            _fParts = F("_rs"); _fWas = F("_was"); _fHow = F("_how"); _fOut = F("_at"); _fListed = F("_listed"); _fGen = F("_gen");
            _parts = _fParts.GetValue(null) as List<Renderer>; _was = _fWas.GetValue(null) as List<ShadowCastingMode>; _how = _fHow.GetValue(null) as List<byte>;
            if (_parts == null || _was == null || _how == null) throw new InvalidCastException("GiSunWorld has other lists"); Game.BeforePicture(Before);
        }

        /// <summary>Where everything is that TraceSix took out, once for each of its lists, 2 ms a frame.</summary>
        private static void List()
        {
            if (!(bool)_fListed.GetValue(null)) { Forget(); return; }
            int gen = (int)_fGen.GetValue(null); if (gen != _gen || _parts.Count != _count) { Forget(); _gen = gen; _count = _parts.Count; _box = new Bounds[_count]; _need = new int[_count]; _held = new bool[_count]; }
            if (_ready || _count == 0) return; long since = Stopwatch.GetTimestamp(), end = since + Stopwatch.Frequency / 500;
            for (; _at < _count; _at++)
            {
                if ((_at & 31) == 0 && Stopwatch.GetTimestamp() > end) return; var r = _parts[_at]; if (r == null) continue; var b = r.bounds; b.Expand(Spare * 2f); _box[_at] = b;
                int x0 = To(b.min.x), x1 = To(b.max.x), z0 = To(b.min.z), z1 = To(b.max.z); if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 64) { Large.Add(_at); continue; }
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) { long k = Name(x, z); if (!Cells.TryGetValue(k, out var l)) Cells[k] = l = new List<int>(); l.Add(_at); }
            }
            _ready = true; Plugin.Log.LogInfo($"TraceSix: {_count} parts of the map listed, they stop our light again while it shines");
        }

        private static int To(float v) => Mathf.FloorToInt(v / Cell);
        private static long Name(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>After everything has moved, before the shadows are drawn.</summary>
        private static void Before()
        {
            if (_broken || !_ready) return;
            try
            {
                Lit.Clear(); if (Plugin.On.Value && Plugin.Trace.Value) { MuzzleGlow.Shining(Lit); Shadows.Shining(Lit); } if (Lit.Count == 0 && Held.Count == 0) return;
                long since = Stopwatch.GetTimestamp(); int taken = Mathf.Min((int)_fOut.GetValue(null), Mathf.Min(_parts.Count, _count)); _frame++; // only the first ones are out: TraceSix takes and gives back in order
                foreach (var l in Lit)
                {
                    var at = l.transform.position; float reach = l.range; for (int x = To(at.x - reach), x1 = To(at.x + reach); x <= x1; x++) for (int z = To(at.z - reach), z1 = To(at.z + reach); z <= z1; z++) if (Cells.TryGetValue(Name(x, z), out var some)) Need(some, at, reach * reach, taken);
                    Need(Large, at, reach * reach, taken);
                }
                for (int i = Held.Count - 1; i >= 0; i--)
                {
                    int n = Held[i]; bool still = _need[n] == _frame; if (still || n < taken) Cast(n, still); if (!still) { _held[n] = false; Held.RemoveAt(i); } // given back by TraceSix meanwhile: stays as it is
                }
                if (Lit.Count == 0) return; double ms = (Stopwatch.GetTimestamp() - since) * 1000.0 / Stopwatch.Frequency; _worst = Math.Max(_worst, ms); _most = Math.Max(_most, Held.Count);
                _flashes++; if (!_told && Held.Count > 0) { _told = true; Plugin.Log.LogInfo(FormattableString.Invariant($"TraceSix: {Held.Count} parts of the map cast shadows for {Lit.Count} of our lights, {taken} of {_count} are taken out, {ms:0.00} ms")); } if (taken > 0) _out++;
            }
            catch (Exception e) { Failed(e); }
        }

        private static void Need(List<int> some, Vector3 at, float far, int taken)
        {
            foreach (int n in some) { if (n >= taken || _need[n] == _frame || _how[n] == 0 || _box[n].SqrDistance(at) > far) continue; _need[n] = _frame; if (!_held[n]) { _held[n] = true; Held.Add(n); } }
        }

        private static void Cast(int n, bool on)
        {
            var r = _parts[n]; if (r == null) return;
            if (_how[n] == 2) { if (r.forceRenderingOff == on) r.forceRenderingOff = !on; } // a model that is only there for its shadow
            else if (_how[n] == 1) { var want = on ? _was[n] : ShadowCastingMode.Off; if (r.shadowCastingMode != want) r.shadowCastingMode = want; }
        }

        private static void Forget()
        {
            if (_flashes > 0) Plugin.Log.LogInfo(FormattableString.Invariant($"TraceSix: {_flashes} pictures with our light, {_out} of them while the map was taken out, up to {_most} parts of the map at once, at worst {_worst:0.00} ms"));
            Cells.Clear(); Large.Clear(); Held.Clear(); _ready = false; _at = _count = _most = _flashes = _out = 0; _told = false; _worst = 0;
        }

        private static void Failed(Exception e)
        {
            _broken = true; Plugin.Log.LogWarning($"TraceSix: flashes and tracers shine through walls while its ray tracing is on: {e}");
            try { int taken = _fOut == null || _parts == null ? 0 : Mathf.Min((int)_fOut.GetValue(null), _parts.Count); foreach (int n in Held) if (n < taken) Cast(n, false); } catch (Exception) { } Held.Clear();
        }
    }
}