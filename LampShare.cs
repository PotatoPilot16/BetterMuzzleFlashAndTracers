using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DynamicLights
{
    /// <summary>
    /// With ray tracing on, TraceSix works out for each point of the picture how much of the light of the lamps
    /// gets there, and its light shader multiplies every light by that, also those that are no lamps. A flash was
    /// dark wherever a lamp nearby is blocked. Here that share is off from the shadow map of our light to the end
    /// of the lights of that picture. TraceSix sets its switch again every frame, and the value it had is put
    /// back for the next camera (1.1.0 and 2.0.1 use the same name).
    /// </summary>
    internal static class LampShare
    {
        private static readonly List<Light> LitLights = new List<Light>();
        private static readonly List<Camera> Cameras = new List<Camera>();
        private static CommandBuffer _switchOff;
        private static CommandBuffer _restore;
        private static int _propertyId;
        private static int _errors;
        private static float _lastValue = -1f;
        private static bool _asked;
        private static bool _logged;

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (_asked || !Others.TraceSix)
            {
                return;
            }

            _asked = true;

            try
            {
                _propertyId = Shader.PropertyToID("_GiLampVisOn");
                _switchOff = new CommandBuffer
                {
                    name = "Muzzle flash without lamp share"
                };

                _switchOff.SetGlobalFloat(_propertyId, 0f);
                _restore = new CommandBuffer
                {
                    name = "Lamp share as before"
                };

                Game.BeforePicture(BeforePicture);
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>After TraceSix has set its switch, before the lights are drawn.</summary>
        private static void BeforePicture()
        {
            if (_errors > 0)
            {
                return;
            }

            try
            {
                LitLights.Clear();

                if (Plugin.On.Value)
                {
                    MuzzleGlow.AddLitLights(LitLights);
                    Shadows.AddLitLights(LitLights);
                }

                if (LitLights.Count == 0)
                {
                    return;
                }

                // 2.0.1 may take the shadows of a gun's light away
                foreach (var light in LitLights)
                {
                    if (light.shadows == LightShadows.None)
                    {
                        light.shadows = LightShadows.Soft;
                    }

                    if (light.commandBufferCount == 0)
                    {
                        light.AddCommandBuffer(LightEvent.AfterShadowMap, _switchOff);
                    }
                }

                float currentValue = Shader.GetGlobalFloat(_propertyId);

                if (currentValue != _lastValue)
                {
                    _lastValue = currentValue;
                    _restore.Clear();
                    _restore.SetGlobalFloat(_propertyId, currentValue);
                }

                for (int index = Cameras.Count - 1; index >= 0; index--)
                {
                    if (Cameras[index] == null)
                    {
                        Cameras.RemoveAt(index);
                    }
                }

                foreach (var camera in Camera.allCameras)
                {
                    bool known = false;

                    foreach (var knownCamera in Cameras)
                    {
                        if (knownCamera == camera)
                        {
                            known = true;
                            break;
                        }
                    }

                    if (known)
                    {
                        continue;
                    }

                    Cameras.Add(camera);
                    camera.AddCommandBuffer(CameraEvent.AfterLighting, _restore);
                }

                if (!_logged && currentValue > 0f)
                {
                    _logged = true;
                    Plugin.Log.LogInfo(
                        "TraceSix: its share of the lamp light is on and left out for our lights "
                        + $"({LitLights.Count} now, {Cameras.Count} cameras)");
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        private static void Failed(Exception error)
        {
            if (++_errors == 1)
            {
                Plugin.Log.LogWarning(
                    $"TraceSix: flashes may stay dark in places while its ray tracing is on: {error}");
            }
        }
    }
}
