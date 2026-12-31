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
    public enum FlashLight
    {
        AsInTheGame,
        WithShadows,
        OnlyTheShooter
    }

    public enum TracerLook
    {
        Realistic,
        VanillaLike,
        Cinematic
    }

    /// <summary>
    /// Muzzle flashes cast shadows, tracers give light and cast shadows too. Only the picture, nothing else is
    /// touched.
    /// </summary>
    [BepInPlugin(Guid, Name, LoaderVersion)]
    [BepInProcess("EscapeFromTarkov.exe")]
    [BepInDependency(HollywoodFx.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(HollywoodGraphics.Guid, BepInDependency.DependencyFlags.SoftDependency)]
#if SPT41
    public class Plugin : BaseUnityPlugin
#else
    public class Plugin : BasePlugin
#endif
    {
        public const string Guid = "com.potatopilot16.bettermuzzleflashandtracers";
        public const string Name = "PotatoPilot16-BetterMuzzleFlashAndTracers";
        public const string Version = "1.1.0";

#if SPT41
        // BepInEx 5 takes numbers only and leaves the mod out if there is a word like beta in it
        private const string LoaderVersion = "1.1.0";
#else
        private const string LoaderVersion = Version;
#endif
#if SPT41
        internal static ManualLogSource Log;
#else
        internal static new ManualLogSource Log;
#endif
        internal static ConfigEntry<bool> On;
        internal static ConfigEntry<bool> TracerShadows;
        internal static ConfigEntry<bool> TraceSixWalls;
        internal static ConfigEntry<FlashLight> FlashKind;
        internal static ConfigEntry<KeyboardShortcut> SwitchKey;
        internal static ConfigEntry<KeyboardShortcut> NextFlashKindKey;
        internal static ConfigEntry<float> TracerShadowStrength;
        internal static ConfigEntry<float> FlashShadowStrength;
        internal static ConfigEntry<float> FlashShadowStart;
        internal static ConfigEntry<float> FlashShadowRange;
        internal static ConfigEntry<float> ShooterReach;
        internal static ConfigEntry<float> ShooterAngle;
        internal static ConfigEntry<float> ShooterBrightness;
        internal static ConfigEntry<int> ShadowQuality;
        internal static ConfigEntry<int> MostTracerShadows;
        internal static ConfigEntry<int> MostFlashShadows;

        /// <summary>1 to 5: 128 to 2048 pixels.</summary>
        internal static int ShadowPixels => 64 << ShadowQuality.Value;
        internal static FlashLight ActiveFlashKind => On.Value ? FlashKind.Value : FlashLight.AsInTheGame;

#if SPT41
        private void Awake()
        {
            Log = Logger;
            Bind();
        }

        private T AddComponent<T>()
            where T : Component => gameObject.AddComponent<T>();
#else
        public override void Load()
        {
            Log = base.Log;
            Bind();
        }
#endif
        private void Bind()
        {
            const string generalSection = "1. General";
            const string performanceSection = "2. Performance";
            const string flashSection = "3. Muzzle flashes";
            const string tracerSection = "4. Tracers";
            OldSettings.Rename(Config);
            On = Config.Bind(generalSection, "Mod switched on", true,
                Menu.Simple(1, "Off: everything exactly as in the game."));
            SwitchKey = Config.Bind(generalSection, "Switch on / off (key)", KeyboardShortcut.Empty,
                Menu.Simple(2, "Press it in a raid to compare with the game."));
            TracerShadowStrength = Config.Bind(tracerSection, "Light: darkness of the shadows (percent)", 100f,
                Menu.Advanced("Lower lets a little of the light through, as if it bounced off the walls.",
                new AcceptableValueRange<float>(0f, 100f)));
            ShadowQuality = Config.Bind(performanceSection, "Shadow quality", 3,
                Menu.Simple(1, "1: soft edges, fastest. 3: good. 5: razor sharp, slow. For tracers and muzzle flashes.",
                new AcceptableValueRange<int>(1, 5)));
            TracerShadows = Config.Bind(tracerSection, "Light: casts shadows", true,
                Menu.Advanced("People, walls and things throw shadows in the light of tracers. How many at once: "
                    + "section 2."));
            MostTracerShadows = Config.Bind(performanceSection, "Tracer lights with shadows at once", 12,
                Menu.Simple(3, "Costs only while tracers fly. The nearest ones, each tracer has up to 6 lights, and "
                    + "as many as are left fade out behind it. Lower gives more frames per second.",
                    new AcceptableValueRange<int>(1, 24)));
            FlashKind = Config.Bind(flashSection, "Light of muzzle flashes", FlashLight.WithShadows,
                Menu.Advanced("WithShadows: as bright and as wide as in the game, but people, walls and things "
                    + "throw shadows, and the light no longer shines through them. OnlyTheShooter: a short light on "
                    + "the upper body, arms and gun of whoever fires. AsInTheGame: 6 to 12 m in all directions, "
                    + "straight through everything."));
            NextFlashKindKey = Config.Bind(flashSection, "Next kind of light (key)", KeyboardShortcut.Empty,
                Menu.Advanced("Press it in a raid to compare."));
            FlashShadowStrength = Config.Bind(flashSection, "Shadows: darkness (percent)", 100f,
                Menu.Advanced("Lower lets a little of the light through, as if it bounced off the walls.",
                new AcceptableValueRange<float>(0f, 100f)));
            FlashShadowRange = Config.Bind(flashSection, "Shadows: only within (m)", 100f,
                Menu.Advanced("Of the camera. Flashes further away look as in the game. The game itself stops all "
                    + "shadows at about 80 m: beyond that, this mod raises the limit for a few seconds whenever a "
                    + "distant gun fires, which costs frames per second.", new AcceptableValueRange<float>(5f, 250f)));
            MostFlashShadows = Config.Bind(performanceSection, "Muzzle flashes with shadows at once", 10,
                Menu.Simple(2, "Costs only while guns fire. The nearest guns.", new AcceptableValueRange<int>(1, 20)));
            FlashShadowStart = Config.Bind(flashSection, "Shadows: start away from the muzzle (m)", .4f,
                Menu.Advanced("Anything closer throws no shadow. Otherwise the gun itself would throw a huge one. "
                    + "Walls this close still do, so that no light gets through.",
                    new AcceptableValueRange<float>(.1f, 1f)));
            ShooterReach = Config.Bind(flashSection, "Only the shooter: reach (m)", 1.6f,
                Menu.Advanced("From the muzzle. Below about 1.7 the floor under somebody standing stays dark.",
                new AcceptableValueRange<float>(.5f, 6f)));
            ShooterAngle = Config.Bind(flashSection, "Only the shooter: width (degrees)", 90f,
                Menu.Advanced("Wider reaches further down the body.", new AcceptableValueRange<float>(30f, 160f)));
            ShooterBrightness = Config.Bind(flashSection, "Only the shooter: brightness (times the flash of the game)",
                3f, Menu.Advanced("A light with a short reach fades faster, so it has to be stronger to look the "
                    + "same on the body.", new AcceptableValueRange<float>(0f, 15f)));
            TraceSixWalls = Config.Bind("7. Other mods", "TraceSix: walls stop our light", true,
                Menu.Advanced("Only with TraceSix and its ray tracing switched on. It takes the map and the people "
                    + "near you out of the normal shadows of the game, so flashes and tracers would shine through "
                    + "them. This puts what is around the light back for as long as it shines."));

            try
            {
                new Harmony(Guid).Patch(AccessTools.DeclaredMethod(typeof(MuzzleLight), "Start")
                    ?? throw new MissingMethodException("MuzzleLight.Start"),
                    postfix: new HarmonyMethod(typeof(MuzzleGlow), nameof(MuzzleGlow.AfterLightStarted)));
            }
            catch (Exception error)
            {
                Log.LogError($"Muzzle flash lights not hooked, they stay as in the game: {error.Message}");
            }

            try
            {
                new Harmony(Guid).Patch(AccessTools.DeclaredMethod(typeof(MuzzleManager), "UpdateLights")
                    ?? throw new MissingMethodException("MuzzleManager.UpdateLights"),
                    postfix: new HarmonyMethod(typeof(GunShadow), nameof(GunShadow.AfterLightFound)));
            }
            catch (Exception error)
            {
                Log.LogWarning($"Muzzle brakes throw a shadow in their own flash: {error.Message}");
            }

            Visuals.Bind(Config, Guid);
            HollywoodFx.Bind(Config, generalSection);
            HollywoodGraphics.Bind(Config, generalSection);
            AddComponent<Runner>();
            Notice.Instance = AddComponent<Notice>();
            Notice.Instance.enabled = false;
            Log.LogInfo($"Better Muzzle Flash & Tracers {Version} ready");
        }
    }

    public class Runner : MonoBehaviour
    {
#if !SPT41
        public Runner(IntPtr pointer)
            : base(pointer)
        {
        }
#endif
        private static int _errors;

        private void Update()
        {
            GunShadow.Restore();

            if (IsPressed(Plugin.SwitchKey))
            {
                Plugin.On.Value = !Plugin.On.Value;
                Notice.Say(Plugin.On.Value ? "Better Muzzle Flash & Tracers: ON"
                    : "Better Muzzle Flash & Tracers: OFF, as in the game");
            }

            if (IsPressed(Plugin.NextFlashKindKey))
            {
                Plugin.FlashKind.Value = (FlashLight)(((int)Plugin.FlashKind.Value + 1) % 3);
                string kind = Plugin.FlashKind.Value switch
                {
                    FlashLight.WithShadows => "with SHADOWS",
                    FlashLight.OnlyTheShooter => "only the SHOOTER",
                    _ => "as in the GAME"
                };

                Notice.Say("Muzzle flash light: " + kind);
            }

            MuzzleGlow.Tick();
            MuzzleGlow.Hook();
            Visuals.Tick();
            HollywoodFx.Tick();
        }

        private void LateUpdate()
        {
            TracerShowcase.Tick();
            TracerHit.Tick();

            if (_errors >= 5)
            {
                // given up, everything was put back
                return;
            }

            try
            {
                Shadows.Tick();
            }
            catch (Exception error)
            {
                Failed(error);

                if (_errors >= 5)
                {
                    return;
                }
            }

            Walls.Tick();
            Bodies.Tick();
            LampShare.Tick();

            try
            {
                MuzzleGlow.ExtendShadowDistance();
                Reach.Tick();
            }
            catch (Exception error)
            {
                Failed(error);
            }
        }

        /// <summary>After five errors tracers have no shadows until the next start.</summary>
        private static void Failed(Exception error)
        {
            _errors++;
            Plugin.Log.LogError(error);

            if (_errors < 5)
            {
                return;
            }

            Plugin.Log.LogError("Too many errors: tracers have no shadows until the game is started again.");

            try
            {
                Shadows.RemoveShadows();
            }
            catch (Exception)
            {
            }

            try
            {
                Reach.Restore(Reach.GameDistance);
            }
            catch (Exception)
            {
            }
        }

        /// <summary>
        /// Other keys may be held at the same time, for example to walk. Ctrl, Shift or Alt only count if they
        /// are part of the setting.
        /// </summary>
        internal static bool IsPressed(ConfigEntry<KeyboardShortcut> key)
        {
            var shortcut = key.Value;

            if (shortcut.MainKey == KeyCode.None || !Input.GetKeyDown(shortcut.MainKey))
            {
                return false;
            }

            foreach (var modifier in shortcut.Modifiers)
            {
                if (!Input.GetKey(modifier))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
