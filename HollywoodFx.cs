using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
#if SPT41
using BepInEx.Bootstrap;
#endif
using BepInEx.Configuration;
#if !SPT41
using BepInEx.Unity.IL2CPP;
#endif
using HarmonyLib;
using UnityEngine;

namespace DynamicLights
{
    /// <summary>
    /// The names are what the player sees in F12. The menu puts a space before each capital letter, unless there
    /// is a description.
    /// </summary>
    public enum MuzzleLightSource
    {
        [Description("HollywoodFX")]
        HollywoodFX,
        ThisMod
    }

    /// <summary>
    /// Hollywood FX by Janky has muzzle effects of its own, with a light. While they are on, it skips the shot of
    /// the game, so the light of the game, which this mod works on, stays dark. With the default, the light of
    /// this mod, the light of the game is switched on as the game does it, and only the light of Hollywood FX is
    /// left out. Its flames, sparks and smoke stay. Nothing is changed as long as its own light is chosen.
    /// </summary>
    internal static class HollywoodFx
    {
        internal const string Guid = "com.janky.hollywoodfx";

        // the game: a shot out of sight and further away than 20 m gets no light
        private const float HiddenLightRangeSquared = 400f;

        /// <summary>The parts of the muzzle effects that carry a light.</summary>
        private static readonly List<ParticleSystem> TheirLights = new List<ParticleSystem>();

        private static ConfigEntry<MuzzleLightSource> _source;
#if SPT41
        private static AccessTools.FieldRef<MuzzleManager, float> _lightEndTime;
        private static AccessTools.FieldRef<MuzzleManager, float> _flashProbability;
        private static FieldInfo _particleSystemsField;
#else
        private static FieldInfo _emittersField;
        private static FieldInfo _particleSystemField;
#endif
        private static bool _theirLightsOff;
        private static int _errors;

        private static bool OursWanted => _source != null && _errors < 5 && Plugin.On.Value
            && _source.Value == MuzzleLightSource.ThisMod;

        private static bool IsInstalled
        {
            get
            {
#if SPT41
                return Chainloader.PluginInfos.ContainsKey(Guid);
#else
                return IL2CPPChainloader.Instance.Plugins.ContainsKey(Guid);
#endif
            }
        }

        /// <summary>Only with Hollywood FX installed there is a setting, and only then anything is attached.</summary>
        internal static void Bind(ConfigFile config, string section)
        {
            if (!IsInstalled)
            {
                return;
            }

            try
            {
                var effectsType = AccessTools.TypeByName("HollywoodFX.Muzzle.MuzzleEffects")
                    ?? throw new TypeLoadException("HollywoodFX.Muzzle.MuzzleEffects");
#if SPT41
                _particleSystemsField = AccessTools.Field(effectsType, "ParticleSystems")
                    ?? throw new MissingFieldException("MuzzleEffects", "ParticleSystems");
                _lightEndTime = AccessTools.FieldRefAccess<MuzzleManager, float>("_nextTime");
                _flashProbability = AccessTools.FieldRefAccess<MuzzleManager, float>("_summaryJetsProbability");
#else
                var groupType = AccessTools.TypeByName("HollywoodFX.Particles.EffectBundle")
                    ?? throw new TypeLoadException("HollywoodFX.Particles.EffectBundle");
                var emitterType = AccessTools.TypeByName("HollywoodFX.Particles.Emitter")
                    ?? throw new TypeLoadException("HollywoodFX.Particles.Emitter");
                _emittersField = AccessTools.Field(groupType, "Emitters")
                    ?? throw new MissingFieldException("EffectBundle", "Emitters");
                _particleSystemField = AccessTools.Field(emitterType, "Main")
                    ?? throw new MissingFieldException("Emitter", "Main");
                var loadGroups = AccessTools.DeclaredMethod(groupType, "LoadPrefab")
                    ?? throw new MissingMethodException("EffectBundle", "LoadPrefab");
#endif
                var constructor = AccessTools.GetDeclaredConstructors(effectsType, false)[0];
                var shot = AccessTools.DeclaredMethod(typeof(MuzzleManager), "Shot")
                    ?? throw new MissingMethodException("MuzzleManager", "Shot");

                var harmony = new Harmony(Plugin.Guid + ".hollywoodfx");
#if !SPT41
                harmony.Patch(loadGroups,
                    postfix: new HarmonyMethod(typeof(HollywoodFx), nameof(AfterGroupsLoaded)));
#endif
                harmony.Patch(constructor,
                    postfix: new HarmonyMethod(typeof(HollywoodFx), nameof(AfterEffectsCreated)));
                harmony.Patch(shot, postfix: new HarmonyMethod(typeof(HollywoodFx), nameof(AfterShot)));
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"Hollywood FX: its muzzle light cannot be replaced: {error.Message}");
                return;
            }

            _source = config.Bind(section, "Hollywood FX: muzzle flash light", MuzzleLightSource.ThisMod,
                Menu.Simple(6, "Which mod lights up the surroundings of a shot. HollywoodFX: its own light. ThisMod: "
                    + "the light of this mod, blocked by walls and people, also with the ray tracing of TraceSix. "
                    + "The flames, sparks and smoke of Hollywood FX stay either way. Can be changed in a raid."));
            Plugin.Log.LogInfo($"Hollywood FX found, muzzle flash light: {_source.Value}");
        }

        /// <summary>Every frame: follows the setting and the switch of the whole mod.</summary>
        internal static void Tick()
        {
            if (_source == null || _theirLightsOff == OursWanted)
            {
                return;
            }

            _theirLightsOff = OursWanted;
            SwitchTheirLights(!_theirLightsOff);
        }

#if !SPT41
        /// <summary>
        /// The game for SPT 5.0 comes without the part of Unity that tells whether particles have a light. In
        /// Hollywood FX these are the groups "Muzzle_Light" and "Muzzle_Light_Dim", so they are taken from the list
        /// of groups that it has just loaded.
        /// </summary>
        public static void AfterGroupsLoaded(object __result)
        {
            try
            {
                if (!(__result is IDictionary groups))
                {
                    return;
                }

                foreach (DictionaryEntry group in groups)
                {
                    if (!((string)group.Key).StartsWith("Muzzle_Light", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foreach (object emitter in (IEnumerable)_emittersField.GetValue(group.Value))
                    {
                        TheirLights.Add((ParticleSystem)_particleSystemField.GetValue(emitter));
                    }
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }
#endif

        /// <summary>At the start of a raid, once for the player and once for everybody else.</summary>
        public static void AfterEffectsCreated(object __instance)
        {
            try
            {
                // those of the raid before
                TheirLights.RemoveAll(particleSystem => particleSystem == null);

#if SPT41
                if (!(_particleSystemsField.GetValue(__instance) is IEnumerable particleSystems))
                {
                    return;
                }

                foreach (ParticleSystem parent in particleSystems)
                {
                    foreach (var particleSystem in parent.GetComponentsInChildren<ParticleSystem>(true))
                    {
                        if (particleSystem.lights.enabled)
                        {
                            TheirLights.Add(particleSystem);
                        }
                    }
                }
#endif

                Plugin.Log.LogInfo($"Hollywood FX: {TheirLights.Count} parts of its muzzle effects have a light");
                _theirLightsOff = OursWanted;

                if (_theirLightsOff)
                {
                    SwitchTheirLights(false);
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>
        /// After MuzzleManager.Shot, also when Hollywood FX has skipped it. The two steps are those of the game: how
        /// long the light is on, and how far it reaches this time. __0: the gun is in sight. __1: squared distance to
        /// the camera.
        /// </summary>
        public static void AfterShot(MuzzleManager __instance, bool __0, float __1, bool __runOriginal)
        {
            if (__runOriginal || !OursWanted || __instance.Light == null)
            {
                return;
            }

            try
            {
                float lightEndTime = Time.time + __instance.ShotLength;
#if SPT41
                _lightEndTime(__instance) = lightEndTime;
                float flashProbability = _flashProbability(__instance);
#else
                __instance._nextTime = lightEndTime;
                float flashProbability = __instance._summaryJetsProbability;
#endif

                // a suppressor without a flash gives no light
                bool hasFlash = flashProbability > 0f;

                if (hasFlash && (__0 || __1 < HiddenLightRangeSquared))
                {
                    __instance.Light.OnShot();
                }
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        private static void SwitchTheirLights(bool enable)
        {
            foreach (var particleSystem in TheirLights)
            {
                if (particleSystem != null)
                {
                    SwitchLight(particleSystem, enable);
                }
            }
        }

#if SPT41
        private static void SwitchLight(ParticleSystem particleSystem, bool enable)
        {
            var lights = particleSystem.lights;
            lights.enabled = enable;
        }
#else
        /// <summary>They show nothing but their light, so they are switched off as a whole.</summary>
        private static void SwitchLight(ParticleSystem particleSystem, bool enable)
        {
            particleSystem.gameObject.SetActive(enable);
        }
#endif

        /// <summary>After five errors its own light is used until the next start.</summary>
        private static void Failed(Exception error)
        {
            _errors++;
            Plugin.Log.LogError($"Hollywood FX: {error}");
        }
    }
}
