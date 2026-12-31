using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
#if SPT41
using EffectsCommutator = Systems.Effects.EffectsCommutator;
#else
using EffectsCommutator = Il2CppSystems.Effects.EffectsCommutator;
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
#endif

namespace DynamicLights
{
    /// <summary>
    /// Tracer rounds give light, glow brighter and have a round shape (TracerGlow). Only the picture, the bullets
    /// are not touched. On by default.
    /// </summary>
    internal static class Visuals
    {
        internal static ConfigEntry<bool> On;
        internal static ConfigEntry<bool> TracersGiveLight;
        internal static ConfigEntry<bool> BrighterGlow;
        internal static ConfigEntry<bool> RoundShape;
        internal static ConfigEntry<bool> SameForAllCalibers;
        internal static ConfigEntry<bool> RifleLaser;
        internal static ConfigEntry<bool> SparksOnHit;
        internal static ConfigEntry<bool> SteelFlash;
        internal static ConfigEntry<TracerLook> Look;
        internal static ConfigEntry<bool> SmoothFlight;
        internal static ConfigEntry<float> IgniteDistance;
        internal static ConfigEntry<bool> ShorterNearGun;
        internal static ConfigEntry<float> TracerBurnTime;
        internal static ConfigEntry<bool> BounceFlicker;
        private static ConfigEntry<KeyboardShortcut> _switchKey;
        internal static TracerLook ActiveLook => TracerShowcase.ShownLook ?? Look.Value;
        internal static bool VanillaLike => ActiveLook == TracerLook.VanillaLike;
        internal static bool Cinematic => ActiveLook == TracerLook.Cinematic;

        /// <summary>The streaks that the game draws itself can not be changed.</summary>
        private static bool OwnStreaks => RoundShape.Value || VanillaLike;

        /// <summary>m</summary>
        internal static float ActiveIgniteDistance => OwnStreaks ? IgniteDistance.Value : 0f;

        /// <summary>m, the stretch after the gun that a streak does not reach back into. 0: right to the gun.</summary>
        internal static float ActiveGapAtGun => ShorterNearGun.Value ? ActiveIgniteDistance : 0f;

        /// <summary>s, 0: as long as in the game.</summary>
        internal static float ActiveBurnTime => OwnStreaks ? TracerBurnTime.Value : 0f;

        internal static bool ActiveBounceFlicker => OwnStreaks && BounceFlicker.Value;
        internal static ConfigEntry<float> LightBrightness;
        internal static ConfigEntry<float> LightReach;
        internal static ConfigEntry<float> LitPathLength;
        internal static ConfigEntry<float> Afterglow;
        internal static ConfigEntry<float> LightRange;
        internal static ConfigEntry<float> HaloStrength;
        internal static ConfigEntry<float> HaloWidth;
        internal static ConfigEntry<float> CoreBrightness;
        internal static ConfigEntry<float> LaserLength;
        internal static ConfigEntry<float> LaserThickness;
        internal static ConfigEntry<float> LaserBrightness;
        internal static ConfigEntry<float> HitLightBrightness;
        internal static ConfigEntry<float> HitChance;
        internal static ConfigEntry<float> HitFlashBrightness;
        internal static ConfigEntry<float> BurnShare;
        internal static ConfigEntry<float> BurnTime;
        internal static ConfigEntry<float> BurnBrightness;
        internal static ConfigEntry<float> ImpactLight;
        internal static ConfigEntry<float> BurnLight;
        internal static ConfigEntry<float> MetalLightPercent;
        internal static ConfigEntry<float> MetalGlowPercent;
        internal static ConfigEntry<float> SteelChance;
        internal static ConfigEntry<float> SteelBrightness;
        internal static ConfigEntry<float> SteelReach;
        internal static ConfigEntry<int> LightsPerTracer;
        internal static ConfigEntry<int> MostLitTracers;
        internal static ConfigEntry<int> SparkCount;
        internal static ConfigEntry<int> MostHits;

        internal static void Bind(ConfigFile config, string guid)
        {
            TracerShowcase.Bind(config);
            const string generalSection = "1. General";
            const string tracerSection = "4. Tracers";
            On = config.Bind(generalSection, "Tracers: light and smooth look", true,
                Menu.Simple(3, "Tracer rounds light up what they fly past and have a smooth, round shape. Off: "
                    + "exactly as in the game."));
            Look = config.Bind(generalSection, "Tracers: look", TracerLook.Realistic,
                Menu.Simple(4, "Realistic: rifle rounds are a long, bright line, every caliber is equally bright. "
                    + "VanillaLike: size, colors and brightness of the game, only smooth and round where the game "
                    + "shows a plus sign. Cinematic: like Realistic, but with more red or green and less white. "
                    + "All give light."));
            SmoothFlight = config.Bind(tracerSection, "Smooth flight", true,
                Menu.Advanced("Not for the look VanillaLike. A bullet moves up to 16 m from one picture to the next at "
                    + "60 frames per second. On: the streak always covers all of that way, so there are no gaps, "
                    + "and it flies right up to what it hits. Off: it jumps from place to place and disappears "
                    + "before the wall."));
            IgniteDistance = config.Bind(tracerSection, "Full brightness after (m)", 10f,
                Menu.Advanced("A tracer has just caught fire when it leaves the gun: streak and light are faint "
                    + "there and grow until they are at full brightness this far away at the latest. Every tracer "
                    + "is a little different: at 10 m, somewhere from 6 to 10 m. Does nothing while \"Round, "
                    + "natural shape\" is off, except for VanillaLike. 0: at full brightness from the muzzle on, as "
                    + "in the game.", new AcceptableValueRange<float>(0f, 100f)));
            ShorterNearGun = config.Bind(tracerSection, "Shorter streak near the gun", true,
                Menu.Advanced("On: the streak does not reach back into the first meters, where the tracer was still "
                    + "faint (\"Full brightness after\"). Off: right after the shot it reaches back to the gun."));
            TracerBurnTime = config.Bind(tracerSection, "Burns out after (s)", 2f,
                Menu.Advanced("A tracer that has flown this long starts to flicker and goes out within a second. "
                    + "After 2 s most rifle rounds are 700 to 1000 m away. Does nothing while \"Round, natural "
                    + "shape\" is off, except for VanillaLike. 0: it burns as long as in the game.",
                    new AcceptableValueRange<float>(0f, 7f)));
            BounceFlicker = config.Bind(tracerSection, "Flickers after a bounce", true,
                Menu.Advanced("A tracer that has bounced off something flickers a little from then on. Does nothing "
                    + "while \"Round, natural shape\" is off, except for VanillaLike."));
            _switchKey = config.Bind(tracerSection, "Switch on / off (key)", KeyboardShortcut.Empty,
                Menu.Advanced("Press it in a raid to compare with the game's own tracers."));
            TracersGiveLight = config.Bind(tracerSection, "Light up their surroundings", true,
                Menu.Advanced("Best seen at night, indoors, and where a tracer passes close to a wall or the ground."));
            LightBrightness = config.Bind(tracerSection, "Light: brightness", 2.5f,
                Menu.Advanced("About 1 to 2 is as bright as a muzzle flash in the game.",
                new AcceptableValueRange<float>(0f, 15f)));
            LightReach = config.Bind(tracerSection, "Light: reach (m)", 4f,
                Menu.Advanced("How far the light goes to the sides. Only the nearest have shadows (section 2), the "
                    + "others shine through thin walls. Longer costs more frames per second.",
                    new AcceptableValueRange<float>(2f, 30f)));
            LitPathLength = config.Bind(tracerSection, "Light: length of the lit path (m)", 1f,
                Menu.Advanced("Behind the bullet, at least this far. A bullet flies about 15 m from one picture to "
                    + "the next, and all of that is always lit.", new AcceptableValueRange<float>(1f, 40f)));
            Afterglow = config.Bind(tracerSection, "Light: afterglow (ms)", 50f,
                Menu.Advanced("Each lit place fades this long instead of going dark in the next picture, so the "
                    + "light runs along smoothly. While tracer lights cast shadows, their number (section 2) also "
                    + "limits how many places fade at once. 0: none.", new AcceptableValueRange<float>(0f, 300f)));
            LightsPerTracer = config.Bind(tracerSection, "Light: lights per tracer", 6,
                Menu.Advanced("Spread along the lit path. Fewer gives more frames per second, but the path looks "
                    + "spotty.", new AcceptableValueRange<int>(1, 8)));
            MostLitTracers = config.Bind(tracerSection, "Light: tracers with light at once", 6,
                Menu.Advanced("The nearest ones.", new AcceptableValueRange<int>(1, 20)));
            LightRange = config.Bind(tracerSection, "Light: only within (m)", 500f,
                Menu.Advanced("Of the camera.", new AcceptableValueRange<float>(20f, 1000f)));
            RoundShape = config.Bind(tracerSection, "Round, natural shape", true,
                Menu.Advanced("Not for VanillaLike. A soft streak with a round front and a thin, fading tail. Off: the "
                    + "shape of the game, two flat sheets crossed, which look like a plus sign when the bullet "
                    + "flies at you."));
            SameForAllCalibers = config.Bind(tracerSection, "Same look for every caliber", true,
                Menu.Advanced("Not for the look VanillaLike. All tracers get the size, length and brightness of "
                    + "5.56 M856A1, in red or green. Colors given by other mods stay, only equally bright. Off: as "
                    + "in the game, where slow rounds look bigger and some rounds are much brighter than others. "
                    + "The size needs the round, natural shape."));
            RifleLaser = config.Bind(tracerSection, "Rifle tracers look like a laser", true,
                Menu.Advanced("Not for VanillaLike. Rifle rounds, those of machine guns and sniper rifles too, are a "
                    + "long, straight line. Pistol and shotgun rounds stay as they are. "
                    + "Needs the round, natural shape."));
            LaserLength = config.Bind(tracerSection, "Realistic: length (times)", 2.5f,
                Menu.Advanced("For Cinematic too. Of the usual streak, which is about 4 to 5 m long. "
                    + "With smooth flight it is never shorter than the way from one picture to the next. After a "
                    + "bounce it is shorter, because the bullet is slower.",
                new AcceptableValueRange<float>(1f, 10f)));
            LaserThickness = config.Bind(tracerSection, "Realistic: thickness (percent)", 100f,
                Menu.Advanced("For Cinematic too. 100: as thick as tracers are in the game.",
                new AcceptableValueRange<float>(10f, 200f)));
            LaserBrightness = config.Bind(tracerSection, "Realistic: brightness (times)", 1.5f,
                Menu.Advanced("For Cinematic too. Of the solid line, without the glow set below. "
                    + "1: the color of the game.",
                new AcceptableValueRange<float>(.2f, 6f)));
            BrighterGlow = config.Bind(tracerSection, "Brighter glow", true,
                Menu.Advanced("Not for VanillaLike. A hot core and a soft halo around the game's own streak."));
            CoreBrightness = config.Bind(tracerSection, "Glow: core brightness", 3f,
                Menu.Advanced("0: no core.", new AcceptableValueRange<float>(0f, 15f)));
            HaloStrength = config.Bind(tracerSection, "Glow: halo strength (percent)", 25f,
                Menu.Advanced("0: no halo.", new AcceptableValueRange<float>(0f, 100f)));
            HaloWidth = config.Bind(tracerSection, "Glow: halo width (times the streak)", 4f,
                Menu.Advanced("", new AcceptableValueRange<float>(1.5f, 12f)));
            const string hitSection = "5. Where tracers hit";
            SparksOnHit = config.Bind(generalSection, "Tracers: sparks where they hit", true,
                Menu.Simple(5, "A short flash and thin sparks in the color of the tracer. Some bullets bury "
                    + "themselves and burn off. Only with the light and smooth look switched on."));
            HitChance = config.Bind(hitSection, "How often (percent of the hits)", 100f,
                Menu.Advanced("100: every tracer flashes and sparks. Lower: some just hit, as in the game.",
                new AcceptableValueRange<float>(0f, 100f)));
            HitFlashBrightness = config.Bind(hitSection, "Flash: brightness (percent)", 25f,
                Menu.Advanced("Of the flash you see at the moment of the hit. Its light on the surroundings is set "
                    + "below. On metal only the flash of the game is seen. 0: no flash.",
                    new AcceptableValueRange<float>(0f, 100f)));
            SparkCount = config.Bind(hitSection, "Number of sparks", 14,
                Menu.Advanced("On hard ground. 0: only the flash.", new AcceptableValueRange<int>(0, 40)));
            HitLightBrightness = config.Bind(hitSection, "Light: brightness", 3f,
                Menu.Advanced("Of all light that hits throw on their surroundings, only the four nearest. 0: no light.",
                new AcceptableValueRange<float>(0f, 15f)));
            ImpactLight = config.Bind(hitSection, "Light: of the impact (percent)", 60f,
                Menu.Advanced("The short flash of light at the moment of the hit.",
                new AcceptableValueRange<float>(0f, 100f)));
            BurnLight = config.Bind(hitSection, "Light: of a bullet burning off (percent)", 100f,
                Menu.Advanced("It flickers and fades with the fire.", new AcceptableValueRange<float>(0f, 300f)));
            BurnShare = config.Bind(hitSection, "Burning off: share (percent)", 50f,
                Menu.Advanced("Of the hits above that get stuck, this many bury themselves and burn off in the "
                    + "hole, flickering and spitting small sparks. The others flash and spark. 0: never, 100: always.",
                    new AcceptableValueRange<float>(0f, 100f)));
            BurnTime = config.Bind(hitSection, "Burning off: how long (s)", 1f,
                Menu.Advanced("About this long, every bullet a little different.",
                new AcceptableValueRange<float>(.5f, 8f)));
            BurnBrightness = config.Bind(hitSection, "Burning off: brightness (percent)", 100f,
                Menu.Advanced("Of the burning bullet and its sparks. Its light on the surroundings is set above.",
                new AcceptableValueRange<float>(10f, 300f)));
            MostHits = config.Bind(hitSection, "Hits at once", 12,
                Menu.Advanced("The newest ones.", new AcceptableValueRange<int>(1, 40)));
            const string steelSection = "6. Bullets hit metal";
            SteelFlash = config.Bind(steelSection, "Flash of light on steel", true,
                Menu.Advanced("Any bullet that hits metal, not only tracers, now and then throws a short, weak "
                    + "light on its surroundings. The sparks are those of the game."));
            SteelChance = config.Bind(steelSection, "How often (percent of the hits)", 25f,
                Menu.Advanced("100: every hit on metal.", new AcceptableValueRange<float>(0f, 100f)));
            SteelBrightness = config.Bind(steelSection, "Brightness", .8f,
                Menu.Advanced("About 1 to 2 is as bright as a muzzle flash in the game.",
                new AcceptableValueRange<float>(0f, 5f)));
            SteelReach = config.Bind(steelSection, "Reach (m)", 4f,
                Menu.Advanced("How far the light goes.", new AcceptableValueRange<float>(1f, 15f)));
            MetalGlowPercent = config.Bind(steelSection, "Glow of the sparks (percent)", 150f,
                Menu.Advanced("A small, soft glow in the color of the sparks at the moment of the hit. It is only "
                    + "there when the light below is under 100. 0: none.", new AcceptableValueRange<float>(0f, 300f)));
            MetalLightPercent = config.Bind(steelSection, "Light where bullets hit metal (percent)", 30f,
                Menu.Advanced("The light where a bullet hits metal. Below 100 the white flash of the game is left "
                    + "out there, because it hides the sparks, and the light only shines on the surroundings. 100: "
                    + "as in the game.", new AcceptableValueRange<float>(0f, 100f)));

            // on its own: if this fails, the shadows still work
            var harmony = new Harmony(guid + ".picture");
            void PatchAfter(Type type, string method, Type patchType, string patchMethod)
            {
                try
                {
                    harmony.Patch(AccessTools.DeclaredMethod(type, method)
                        ?? throw new MissingMethodException(type.Name, method),
                        postfix: new HarmonyMethod(patchType, patchMethod));
                }
                catch (Exception error)
                {
                    Plugin.Log.LogError(
                        $"{type.Name}.{method} not hooked, the picture stays as in the game: {error.Message}");
                }
            }

            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(TracersLight), "CreateTracer")
                    ?? throw new MissingMethodException("TracersLight.CreateTracer"),
                    new HarmonyMethod(typeof(TracerKind), nameof(TracerKind.BeforeTracerAdded)),
                    new HarmonyMethod(typeof(TracerKind), nameof(TracerKind.AfterTracerAdded)));
            }
            catch (Exception error)
            {
                Plugin.Log.LogError(
                    "TracersLight.CreateTracer not hooked, rifle rounds are told apart by their speed: "
                    + error.Message);
            }

            PatchAfter(typeof(EffectsCommutator), "PlayHitEffect", typeof(TracerHit), nameof(TracerHit.AfterBulletHit));
            PatchAfter(typeof(TracersLight), "Update", typeof(TracerGlow), nameof(TracerGlow.AfterTracersDrawn));
            PatchAfter(typeof(TracersLight), "UpdateTracers", typeof(TracerGlow), nameof(TracerGlow.AfterTracersDrawn));
            PatchAfter(typeof(TracersLight), "ClearTracersMesh", typeof(TracerGlow),
                nameof(TracerGlow.AfterTracersCleared));
        }

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (Runner.IsPressed(_switchKey))
            {
                On.Value = !On.Value;
                Notice.Say($"Tracer light and glow: {(On.Value ? "ON" : "OFF, as in the game")}");
            }

            TracerGlow.CheckIdle();
            MetalLight.Tick();
        }
    }
}
