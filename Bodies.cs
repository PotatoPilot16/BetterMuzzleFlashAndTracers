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
    /// The same as Walls, for people and loose things. TraceSix 2.0.1 also takes the characters near the camera out of the shadows of the game, the player too, and looks at each of their
    /// parts again right before every picture. While one of our lights is lit, those within its reach get their shadow back, and the one step of TraceSix that takes it away waits. After
    /// that TraceSix takes them out again by itself. 1.1.0 leaves characters alone, there is nothing to do.
    /// </summary>
    internal static class Bodies
    {
        private static readonly List<Light> Lit = new List<Light>(); private static readonly List<(Vector3 At, float Far)> Near = new List<(Vector3, float)>();
        private static FieldInfo _fTaken, _fPart, _fWas, _fHow; private static IDictionary _taken; private static bool _asked, _broken, _told;

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_asked || !Others.TraceSix) return; _asked = true;
            try
            {
                var t = AccessTools.TypeByName("TraceSix.Source.GiRtDynamic"); if (t == null) return; // 1.1.0
                var one = AccessTools.Inner(t, "Taken") ?? throw new MissingMemberException("GiRtDynamic", "Taken"); FieldInfo F(Type of, string name) => AccessTools.Field(of, name) ?? throw new MissingFieldException(of.Name, name);
                _fTaken = F(t, "_taken"); _fPart = F(one, "r"); _fWas = F(one, "was"); _fHow = F(one, "how"); _taken = _fTaken.GetValue(null) as IDictionary ?? throw new InvalidCastException("GiRtDynamic has another list");
                new Harmony(Plugin.Guid + ".tracesix").Patch(AccessTools.DeclaredMethod(t, "Apply", new[] { one }) ?? throw new MissingMethodException("GiRtDynamic.Apply"), prefix: new HarmonyMethod(typeof(Bodies), nameof(May)));
                Game.BeforePicture(Before);
            }
            catch (Exception e) { Failed(e); }
        }

        /// <summary>After everything has moved, before the camera looks for what casts shadows.</summary>
        private static void Before()
        {
            Near.Clear(); if (_broken || !Plugin.On.Value || !Plugin.Trace.Value) return;
            try
            {
                Lit.Clear(); MuzzleGlow.Shining(Lit); Shadows.Shining(Lit); if (Lit.Count == 0) return; foreach (var l in Lit) Near.Add((l.transform.position, l.range * l.range));
                if (_taken.Count == 0) return; int n = 0;
                foreach (var one in _taken.Values)
                {
                    var r = _fPart.GetValue(one) as Renderer; if (r == null || !Within(r)) continue; int how = (byte)_fHow.GetValue(one);
                    if (how == 2) { if (r.forceRenderingOff) r.forceRenderingOff = false; n++; } // a model that is only there for its shadow, such as the player's own body
                    else if (how == 1) { var was = (ShadowCastingMode)_fWas.GetValue(one); if (r.shadowCastingMode != was) r.shadowCastingMode = was; n++; }
                }
                if (!_told && n > 0) { _told = true; Plugin.Log.LogInfo($"TraceSix: {n} of {_taken.Count} parts of people and things cast shadows for {Lit.Count} of our lights"); }
            }
            catch (Exception e) { Failed(e); }
        }

        /// <summary>Before TraceSix takes one part out. False: not while our light shines on it, it asks again for the next picture.</summary>
        public static bool May(object __0)
        {
            if (_broken || Near.Count == 0) return true;
            try { var r = _fPart.GetValue(__0) as Renderer; return r == null || !Within(r); } catch (Exception e) { Failed(e); return true; }
        }

        private static bool Within(Renderer r) { var box = r.bounds; foreach (var (at, far) in Near) if (box.SqrDistance(at) <= far) return true; return false; }

        /// <summary>From now on TraceSix does as it likes: it takes everything out again before the next picture.</summary>
        private static void Failed(Exception e) { if (_broken) return; _broken = true; Near.Clear(); Plugin.Log.LogWarning($"TraceSix: people throw no shadow in the light of flashes and tracers while its ray tracing is on: {e}"); }
    }
}