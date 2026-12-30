using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
#if !SPT41
using BepInEx.Unity.IL2CPP;
#endif
using HarmonyLib;
using UnityEngine;
#if !SPT41
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
#endif

namespace DynamicLights
{
    /// <summary>The names are what the player sees in F12.</summary>
    public enum FlashLight { AsInTheGame, WithShadows, OnlyTheShooter }
    public enum TracerLook { Laser, LikeTheGame }

    /// <summary>Muzzle flashes cast shadows, tracers give light and cast shadows too. Only the picture, nothing else is touched.</summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInProcess("EscapeFromTarkov.exe")]
#if SPT41
    public class Plugin : BaseUnityPlugin
#else
    public class Plugin : BasePlugin
#endif
    {
        public const string Guid = "com.potatopilot16.bettermuzzleflashandtracers", Name = "PotatoPilot16-BetterMuzzleFlashAndTracers";
        public const string Version = "1.0.0";

        #if SPT41
        internal static ManualLogSource Log;
#else
        internal static new ManualLogSource Log;
#endif
        internal static ConfigEntry<bool> On, Tracers, Trace; internal static ConfigEntry<FlashLight> Flash; internal static ConfigEntry<KeyboardShortcut> Key, FlashKey;
        internal static ConfigEntry<float> Dark, ShadowDark, ShadowNear, ShadowWithin, ShooterReach, ShooterAngle, ShooterBright; internal static ConfigEntry<int> Quality, MostTracers, ShadowMost;
        /// <summary>1 to 5: 128 to 2048 pixels.</summary>
        internal static int Pixels => 64 << Quality.Value;
        internal static FlashLight Kind => On.Value ? Flash.Value : FlashLight.AsInTheGame;

#if SPT41
        private void Awake() { Log = Logger; Bind(); }
        private T AddComponent<T>() where T : Component => gameObject.AddComponent<T>();
#else
        public override void Load() { Log = base.Log; Bind(); }
#endif

        private void Bind()
        {
            const string all = "1. General", speed = "2. Performance", flash = "3. Muzzle flashes", tracer = "4. Tracers";
            On = Config.Bind(all, "Mod switched on", true, Menu.Simple(1, "Off: everything exactly as in the game."));
            Key = Config.Bind(all, "Switch on / off (key)", KeyboardShortcut.Empty, Menu.Simple(2, "Press it in a raid to compare with the game."));
            Dark = Config.Bind(tracer, "Light: darkness of the shadows (percent)", 100f, Menu.Deep("Lower lets a little of the light through, as if it bounced off the walls.", new AcceptableValueRange<float>(0f, 100f)));
            Quality = Config.Bind(speed, "Shadow quality", 3, Menu.Simple(1, "1: soft edges, fastest. 3: good. 5: razor sharp, slow. For tracers and muzzle flashes.", new AcceptableValueRange<int>(1, 5)));
            Tracers = Config.Bind(tracer, "Light: casts shadows", true, Menu.Deep("People, walls and things throw shadows in the light of tracers. How many at once: section 2."));
            MostTracers = Config.Bind(speed, "Tracer lights with shadows at once", 5, Menu.Simple(3, "Costs only while tracers fly. The nearest ones, each tracer has up to 4 lights.", new AcceptableValueRange<int>(1, 24)));
            Flash = Config.Bind(flash, "Light of muzzle flashes", FlashLight.WithShadows, Menu.Deep("WithShadows: as bright and as wide as in the game, but people, walls and things throw shadows, and the light no longer shines through them. OnlyTheShooter: a short light on the upper body, arms and gun of whoever fires. AsInTheGame: 6 to 12 m in all directions, straight through everything."));
            FlashKey = Config.Bind(flash, "Next kind of light (key)", KeyboardShortcut.Empty, Menu.Deep("Press it in a raid to compare."));
            ShadowDark = Config.Bind(flash, "Shadows: darkness (percent)", 100f, Menu.Deep("Lower lets a little of the light through, as if it bounced off the walls.", new AcceptableValueRange<float>(0f, 100f)));
            ShadowWithin = Config.Bind(flash, "Shadows: only within (m)", 100f, Menu.Deep("Of the camera. Flashes further away look as in the game. The game itself stops all shadows at about 80 m: beyond that, this mod raises the limit for a few seconds whenever a distant gun fires, which costs frames per second.", new AcceptableValueRange<float>(5f, 250f)));
            ShadowMost = Config.Bind(speed, "Muzzle flashes with shadows at once", 10, Menu.Simple(2, "Costs only while guns fire. The nearest guns.", new AcceptableValueRange<int>(1, 20)));
            ShadowNear = Config.Bind(flash, "Shadows: start (m from the muzzle)", .15f, Menu.Deep("Anything closer throws no shadow. Otherwise the muzzle device would block most of the light.", new AcceptableValueRange<float>(.1f, 1f)));
            ShooterReach = Config.Bind(flash, "Only the shooter: reach (m)", 1.6f, Menu.Deep("From the muzzle. Below about 1.7 the floor under somebody standing stays dark.", new AcceptableValueRange<float>(.5f, 6f)));
            ShooterAngle = Config.Bind(flash, "Only the shooter: width (degrees)", 90f, Menu.Deep("Wider reaches further down the body.", new AcceptableValueRange<float>(30f, 160f)));
            ShooterBright = Config.Bind(flash, "Only the shooter: brightness (times the flash of the game)", 3f, Menu.Deep("A light with a short reach fades faster, so it has to be stronger to look the same on the body.", new AcceptableValueRange<float>(0f, 15f)));
            Trace = Config.Bind("7. Other mods", "TraceSix: walls stop our light", true, Menu.Deep("Only with TraceSix and its ray tracing switched on. It takes the map and the people near you out of the normal shadows of the game, so flashes and tracers would shine through them. This puts what is around the light back for as long as it shines."));
            try { new Harmony(Guid).Patch(AccessTools.DeclaredMethod(typeof(MuzzleLight), "Start") ?? throw new MissingMethodException("MuzzleLight.Start"), postfix: new HarmonyMethod(typeof(MuzzleGlow), nameof(MuzzleGlow.Born))); }
            catch (Exception e) { Log.LogError($"Muzzle flash lights not hooked, they stay as in the game: {e.Message}"); }
            Visuals.Bind(Config, Guid); AddComponent<Runner>(); Notice.Instance = AddComponent<Notice>(); Notice.Instance.enabled = false; Log.LogInfo($"Better Muzzle Flash & Tracers {Version} ready");
        }
    }

    public class Runner : MonoBehaviour
    {
#if !SPT41
        public Runner(IntPtr pointer) : base(pointer) { }
#endif
        private static int _errors;

        private void Update()
        {
            if (Down(Plugin.Key)) { Plugin.On.Value = !Plugin.On.Value; Notice.Say(Plugin.On.Value ? "Better Muzzle Flash & Tracers: ON" : "Better Muzzle Flash & Tracers: OFF, as in the game"); }
            if (Down(Plugin.FlashKey)) { Plugin.Flash.Value = (FlashLight)(((int)Plugin.Flash.Value + 1) % 3); Notice.Say($"Muzzle flash light: {(Plugin.Flash.Value == FlashLight.WithShadows ? "with SHADOWS" : Plugin.Flash.Value == FlashLight.OnlyTheShooter ? "only the SHOOTER" : "as in the GAME")}"); }
            MuzzleGlow.Tick(); Visuals.Tick();
        }

        private void LateUpdate()
        {
            TracerHit.Tick(); if (_errors >= 5) return; // given up, everything was put back
            try { Shadows.Tick(); } catch (Exception e) { Failed(e); if (_errors >= 5) return; }
            Walls.Tick(); Bodies.Tick(); LampShare.Tick(); try { MuzzleGlow.Far(); Reach.Tick(); } catch (Exception e) { Failed(e); }
        }

        /// <summary>After five errors tracers have no shadows until the next start.</summary>
        private static void Failed(Exception e)
        {
            _errors++; Plugin.Log.LogError(e); if (_errors < 5) return; Plugin.Log.LogError("Too many errors: tracers have no shadows until the game is started again.");
            try { Shadows.Leave(); } catch (Exception) { } try { Reach.Back(Reach.Game); } catch (Exception) { }
        }

        /// <summary>Other keys may be held at the same time, for example to walk. Ctrl, Shift or Alt only count if they are part of the setting.</summary>
        internal static bool Down(ConfigEntry<KeyboardShortcut> key)
        {
            var k = key.Value; if (k.MainKey == KeyCode.None || !Input.GetKeyDown(k.MainKey)) return false; foreach (var with in k.Modifiers) if (!Input.GetKey(with)) return false; return true;
        }
    }
}
