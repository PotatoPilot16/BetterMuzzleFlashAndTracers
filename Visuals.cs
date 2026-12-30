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
    /// Tracer rounds give light, glow brighter and have a round shape (TracerGlow). Only the picture, the bullets are not touched. On by default.
    /// </summary>
    internal static class Visuals // the enum is what the player sees in F12
    {
        internal static ConfigEntry<bool> On, Lit, Glow, Round, Same, Laser, Hits, SteelOn;
        internal static ConfigEntry<TracerLook> Look; private static ConfigEntry<KeyboardShortcut> _key;
        internal static bool LikeTheGame => Look.Value == TracerLook.LikeTheGame;
        internal static ConfigEntry<float> Bright, Reach, Length, Within, Halo, HaloSize, Core, LaserLong, LaserThick, LaserBright, HitBright, HitChance, HitFlash, BurnShare, BurnTime, BurnBright, LitHit, LitBurn, Metal, SparkGlow, SteelChance, SteelBright, SteelReach;
        internal static ConfigEntry<int> Lamps, Most, Sparks, HitsMost;

        internal static void Bind(ConfigFile config, string guid)
        {
            const string all = "1. General", tracer = "4. Tracers";
            On = config.Bind(all, "Tracers: light and smooth look", true, Menu.Simple(3, "Tracer rounds light up what they fly past and have a smooth, round shape. Off: exactly as in the game."));
            Look = config.Bind(all, "Tracers: look", TracerLook.Laser, Menu.Simple(4, "Laser: rifle rounds are a long, bright line, every caliber is equally bright. LikeTheGame: size, colors and brightness of the game, only smooth and round where the game shows a plus sign. Both give light."));
            _key = config.Bind(tracer, "Switch on / off (key)", KeyboardShortcut.Empty, Menu.Deep("Press it in a raid to compare with the game's own tracers."));
            Lit = config.Bind(tracer, "Light up their surroundings", true, Menu.Deep("Best seen at night, indoors, and where a tracer passes close to a wall or the ground."));
            Bright = config.Bind(tracer, "Light: brightness", 2.5f, Menu.Deep("About 1 to 2 is as bright as a muzzle flash in the game.", new AcceptableValueRange<float>(0f, 15f)));
            Reach = config.Bind(tracer, "Light: reach (m)", 4f, Menu.Deep("How far the light goes to the sides. Only the nearest have shadows (section 2), the others shine through thin walls. Longer costs more frames per second.", new AcceptableValueRange<float>(2f, 30f)));
            Length = config.Bind(tracer, "Light: length of the lit path (m)", 1f, Menu.Deep("Behind the bullet, at least this far. A bullet flies about 15 m from one picture to the next, and all of that is always lit.", new AcceptableValueRange<float>(1f, 40f)));
            Lamps = config.Bind(tracer, "Light: lights per tracer", 4, Menu.Deep("Spread along the lit path. Fewer gives more frames per second, but the path looks spotty.", new AcceptableValueRange<int>(1, 8)));
            Most = config.Bind(tracer, "Light: tracers with light at once", 6, Menu.Deep("The nearest ones.", new AcceptableValueRange<int>(1, 20)));
            Within = config.Bind(tracer, "Light: only within (m)", 150f, Menu.Deep("Of the camera.", new AcceptableValueRange<float>(20f, 1000f)));
            Round = config.Bind(tracer, "Round, natural shape", true, Menu.Deep("Look Laser only. A soft streak with a round front and a thin, fading tail. Off: the shape of the game, two flat sheets crossed, which look like a plus sign when the bullet flies at you."));
            Same = config.Bind(tracer, "Same look for every caliber", true, Menu.Deep("Look Laser only. All tracers get the size, length and brightness of 5.56 M856A1, in red or green. Colors given by other mods stay, only equally bright. Off: as in the game, where slow rounds look bigger and some rounds are much brighter than others. The size needs the round, natural shape."));
            Laser = config.Bind(tracer, "Rifle tracers look like a laser", true, Menu.Deep("Look Laser only. Rifle rounds, those of machine guns and sniper rifles too, are a long, straight line. Pistol and shotgun rounds stay as they are. Needs the round, natural shape."));
            LaserLong = config.Bind(tracer, "Laser: length (times)", 4f, Menu.Deep("Of the usual streak, which is about 4 to 5 m long.", new AcceptableValueRange<float>(1f, 10f)));
            LaserThick = config.Bind(tracer, "Laser: thickness (percent)", 100f, Menu.Deep("100: as thick as tracers are in the game.", new AcceptableValueRange<float>(10f, 200f)));
            LaserBright = config.Bind(tracer, "Laser: brightness (times)", 1.5f, Menu.Deep("Of the solid line, without the glow set below. 1: the color of the game.", new AcceptableValueRange<float>(.2f, 6f)));
            Glow = config.Bind(tracer, "Brighter glow", true, Menu.Deep("Look Laser only. A hot core and a soft halo around the game's own streak."));
            Core = config.Bind(tracer, "Glow: core brightness", 3f, Menu.Deep("0: no core.", new AcceptableValueRange<float>(0f, 15f)));
            Halo = config.Bind(tracer, "Glow: halo strength (percent)", 25f, Menu.Deep("0: no halo.", new AcceptableValueRange<float>(0f, 100f)));
            HaloSize = config.Bind(tracer, "Glow: halo width (times the streak)", 4f, Menu.Deep("", new AcceptableValueRange<float>(1.5f, 12f)));
            const string hit = "5. Where tracers hit";
            Hits = config.Bind(all, "Tracers: sparks where they hit", true, Menu.Simple(5, "A short flash and thin sparks in the color of the tracer. Some bullets bury themselves and burn off. Only with the light and smooth look switched on."));
            HitChance = config.Bind(hit, "How often (percent of the hits)", 100f, Menu.Deep("100: every tracer flashes and sparks. Lower: some just hit, as in the game.", new AcceptableValueRange<float>(0f, 100f)));
            HitFlash = config.Bind(hit, "Flash: brightness (percent)", 25f, Menu.Deep("Of the flash you see at the moment of the hit. Its light on the surroundings is set below. On metal only the flash of the game is seen. 0: no flash.", new AcceptableValueRange<float>(0f, 100f)));
            Sparks = config.Bind(hit, "Number of sparks", 14, Menu.Deep("On hard ground. 0: only the flash.", new AcceptableValueRange<int>(0, 40)));
            HitBright = config.Bind(hit, "Light: brightness", 3f, Menu.Deep("Of all light that hits throw on their surroundings, only the four nearest. 0: no light.", new AcceptableValueRange<float>(0f, 15f)));
            LitHit = config.Bind(hit, "Light: of the impact (percent)", 60f, Menu.Deep("The short flash of light at the moment of the hit.", new AcceptableValueRange<float>(0f, 100f)));
            LitBurn = config.Bind(hit, "Light: of a bullet burning off (percent)", 100f, Menu.Deep("It flickers and fades with the fire.", new AcceptableValueRange<float>(0f, 300f)));
            BurnShare = config.Bind(hit, "Burning off: share (percent)", 50f, Menu.Deep("Of the hits above that get stuck, this many bury themselves and burn off in the hole, flickering and spitting small sparks. The others flash and spark. 0: never, 100: always.", new AcceptableValueRange<float>(0f, 100f)));
            BurnTime = config.Bind(hit, "Burning off: how long (s)", 1f, Menu.Deep("About this long, every bullet a little different.", new AcceptableValueRange<float>(.5f, 8f)));
            BurnBright = config.Bind(hit, "Burning off: brightness (percent)", 100f, Menu.Deep("Of the burning bullet and its sparks. Its light on the surroundings is set above.", new AcceptableValueRange<float>(10f, 300f)));
            HitsMost = config.Bind(hit, "Hits at once", 12, Menu.Deep("The newest ones.", new AcceptableValueRange<int>(1, 40)));
            const string steel = "6. Bullets hit metal";
            SteelOn = config.Bind(steel, "Flash of light on steel", true, Menu.Deep("Any bullet that hits metal, not only tracers, now and then throws a short, weak light on its surroundings. The sparks are those of the game."));
            SteelChance = config.Bind(steel, "How often (percent of the hits)", 25f, Menu.Deep("100: every hit on metal.", new AcceptableValueRange<float>(0f, 100f)));
            SteelBright = config.Bind(steel, "Brightness", .8f, Menu.Deep("About 1 to 2 is as bright as a muzzle flash in the game.", new AcceptableValueRange<float>(0f, 5f)));
            SteelReach = config.Bind(steel, "Reach (m)", 4f, Menu.Deep("How far the light goes.", new AcceptableValueRange<float>(1f, 15f)));
            SparkGlow = config.Bind(steel, "Glow of the sparks (percent)", 150f, Menu.Deep("A small, soft glow in the color of the sparks at the moment of the hit. It is only there when the light below is under 100. 0: none.", new AcceptableValueRange<float>(0f, 300f)));
            Metal = config.Bind(steel, "Light where bullets hit metal (percent)", 30f, Menu.Deep("The light where a bullet hits metal. Below 100 the white flash of the game is left out there, because it hides the sparks, and the light only shines on the surroundings. 100: as in the game.", new AcceptableValueRange<float>(0f, 100f)));
            var h = new Harmony(guid + ".picture"); // on its own: if this fails, the shadows still work
            void After(Type type, string method, Type mine, string with)
            {
                try { h.Patch(AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.Name, method), postfix: new HarmonyMethod(mine, with)); }
                catch (Exception e) { Plugin.Log.LogError($"{type.Name}.{method} not hooked, the picture stays as in the game: {e.Message}"); }
            }
            try { h.Patch(AccessTools.DeclaredMethod(typeof(TracersLight), "CreateTracer") ?? throw new MissingMethodException("TracersLight.CreateTracer"), new HarmonyMethod(typeof(TracerKind), nameof(TracerKind.Before)), new HarmonyMethod(typeof(TracerKind), nameof(TracerKind.After))); }
            catch (Exception e) { Plugin.Log.LogError($"TracersLight.CreateTracer not hooked, rifle rounds are told apart by their speed: {e.Message}"); }
            After(typeof(EffectsCommutator), "PlayHitEffect", typeof(TracerHit), nameof(TracerHit.Landed));
            After(typeof(TracersLight), "Update", typeof(TracerGlow), nameof(TracerGlow.Drawn)); After(typeof(TracersLight), "UpdateTracers", typeof(TracerGlow), nameof(TracerGlow.Drawn)); After(typeof(TracersLight), "ClearTracersMesh", typeof(TracerGlow), nameof(TracerGlow.Emptied));
        }

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (Runner.Down(_key)) { On.Value = !On.Value; Notice.Say($"Tracer light and glow: {(On.Value ? "ON" : "OFF, as in the game")}"); }
            TracerGlow.Watch(); MetalLight.Tick();
        }

    }
}
