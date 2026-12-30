using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DynamicLights
{
    /// <summary>
    /// With ray tracing on, TraceSix works out for each point of the picture how much of the light of the lamps gets there, and its light shader multiplies every light by that, also those
    /// that are no lamps. A flash was dark wherever a lamp nearby is blocked. Here that share is off from the shadow map of our light to the end of the lights of that picture. TraceSix sets
    /// its switch again every frame, and the value it had is put back for the next camera (1.1.0 and 2.0.1 use the same name).
    /// </summary>
    internal static class LampShare
    {
        private static readonly List<Light> Lit = new List<Light>(); private static readonly List<Camera> Eyes = new List<Camera>();
        private static CommandBuffer _off, _back; private static int _id, _errors; private static float _was = -1f; private static bool _asked, _told;

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_asked || !Others.TraceSix) return; _asked = true;
            try
            {
                _id = Shader.PropertyToID("_GiLampVisOn"); _off = new CommandBuffer { name = "Muzzle flash without lamp share" }; _off.SetGlobalFloat(_id, 0f); _back = new CommandBuffer { name = "Lamp share as before" };
                Game.BeforePicture(Before);
            }
            catch (Exception e) { Failed(e); }
        }

        /// <summary>After TraceSix has set its switch, before the lights are drawn.</summary>
        private static void Before()
        {
            if (_errors > 0) return;
            try
            {
                Lit.Clear(); if (Plugin.On.Value) { MuzzleGlow.Shining(Lit); Shadows.Shining(Lit); } if (Lit.Count == 0) return;
                foreach (var l in Lit) { if (l.shadows == LightShadows.None) l.shadows = LightShadows.Soft; if (l.commandBufferCount == 0) l.AddCommandBuffer(LightEvent.AfterShadowMap, _off); } // 2.0.1 may take the shadows of a gun's light away
                float now = Shader.GetGlobalFloat(_id); if (now != _was) { _was = now; _back.Clear(); _back.SetGlobalFloat(_id, now); }
                for (int i = Eyes.Count - 1; i >= 0; i--) if (Eyes[i] == null) Eyes.RemoveAt(i);
                foreach (var c in Camera.allCameras) { bool known = false; foreach (var e in Eyes) if (e == c) { known = true; break; } if (known) continue; Eyes.Add(c); c.AddCommandBuffer(CameraEvent.AfterLighting, _back); }
                if (!_told && now > 0f) { _told = true; Plugin.Log.LogInfo($"TraceSix: its share of the lamp light is on and left out for our lights ({Lit.Count} now, {Eyes.Count} cameras)"); }
            }
            catch (Exception e) { Failed(e); }
        }

        private static void Failed(Exception e) { if (++_errors == 1) Plugin.Log.LogWarning($"TraceSix: flashes may stay dark in places while its ray tracing is on: {e}"); }
    }
}