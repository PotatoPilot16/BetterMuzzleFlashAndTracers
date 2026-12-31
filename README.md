# Better Muzzle Flash & Tracers

Tracer rounds emit physical light that casts shadows and muzzle flash casts shadows on physical objects including yourself. Client-side mod for SPT 4.1.6, 4.1.7, & 5.0.1. This mod is purely cosmetic and does not change any ballistic properties of the game.

![Tracer emitting light and shadows](https://raw.githubusercontent.com/PotatoPilot16/BetterMuzzleFlashAndTracers/main/red-tracer-light.png)

![Muzzle flash casting shadows](https://raw.githubusercontent.com/PotatoPilot16/BetterMuzzleFlashAndTracers/main/muzzle-flash-shadow.png)

https://youtu.be/9MX_IhlH6MM - Video Showcase

## What it does

- **Muzzle flashes:** the light from your gunshot is now blocked by walls and people, up to 100 m away (up to 250 m if you like). Luminosity remains unchanged.
- **Tracers:** they light up their surroundings and glow brighter and cast dynamic shadows as they fly past physical space. Pistol rounds are a round, soft streak, rifle rounds a long, solid line. They leave the gun with a faint glow and grow to full brightness over the first 6 to 10 m, a little different for every tracer (you can change that). After a bounce the streak is short and they flicker a little, and after 2 seconds of flight they sputter and burn out. They fly smoothly, without gaps between two pictures, right up to what they hit. They come in red or green, equally bright for every caliber. Prefer the tracers of the game? Set "Tracers: look" to VanillaLike: same size and colors as in the game, only smooth and round instead of the "plus sign" you see from the front. Set it to Cinematic for more red or green and less white.
- **Tracers that hit something:** a short flash and burning sparks in the color of the tracer. Or the bullet buries itself and burns off in the hole. Both light up their surroundings. The sparks look like those of the game on metal. You can switch this off, or make it rarer in the advanced settings.
- **Bullets on steel:** now and then, any bullet that hits metal throws a short, weak flash of light. The very bright flash of the game on metal is replaced by a small glow, so that you can see the sparks.
- **Tracer showcase:** set a key in section 8 of the F12 menu and press it in a raid. It shows all three looks in turn from the side, away from you, towards you, in full auto and in slow motion, without firing a gun. Only pictures: nobody is hurt.

Each part can be switched off on its own.

Lamps, flashlights, explosions and the sun are left alone, so that a mod that takes care of all light and shadows can do that.

## Install

1. Close the game.
2. Take the download for your SPT version: `SPT-5.0` in its name for 5.0.1, `SPT-4.1` for 4.1.6 and 4.1.7. They cannot be swapped.
3. Extract the zip into your SPT folder, the one with `EscapeFromTarkov.exe`.
4. Start the game.

## Settings

Press F12 in the game and open PotatoPilot16-BetterMuzzleFlashAndTracers. You see only the few settings that matter: what is switched on, and three sliders for performance. No keys are set. You can choose one that switches everything on and off, to compare.

**If you lose too many frames per second in firefights,** lower these first (section 2):

1. "Muzzle flashes with shadows at once"
2. "Tracer lights with shadows at once"
3. "Shadow quality"

For everything else, tick "Advanced settings" at the top of the F12 window. The mod looks as intended without it.

## Uninstall

Delete the folder `BepInEx/plugins/BetterMuzzleFlashAndTracers`. The settings are in `BepInEx/config/com.potatopilot16.bettermuzzleflashandtracers.cfg`.

## Good to know

- **It costs frames per second** only while guns fire and tracers fly.
- **TraceSix by matsix compatibility:** tested together on SPT 4.1.6, 4.1.7 and 5.0.1. While its ray tracing is on, walls and people would let the light of flashes and tracers through, so this mod gives what is around the light its normal shadow back for as long as it shines.
- **Hollywood FX by Janky compatibility:** tested together on SPT 4.1.6, 4.1.7 and 5.0.1. Its muzzle effects bring their own muzzle flash light. "Hollywood FX: muzzle flash light" in the F12 menu decides whether the light of this mod is used (ThisMod, the default) or that one (HollywoodFX). The flames, sparks and smoke of Hollywood FX stay either way. To see its impact effects where tracers hit, switch off "Tracers: sparks where they hit".
- **Hollywood Graphics by Janky compatibility:** tested together on SPT 4.1.6 and 4.1.7. It changes the bloom of the whole picture, so the tracer look Cinematic would lose its strong glow. This mod paints that glow itself then. "Hollywood Graphics: glow of Cinematic (percent)" in the F12 menu sets how strong.
- **Mods that change tracer colors:** made to keep their colors, only equally bright. Not tested yet.
- **Network:** none. The mod only writes its settings file and lines in the BepInEx log.
- **AI:** the code was written by Claude (Anthropic), an AI coding agent. PotatoPilot16 designed the mod and tested it in the game.

## Reporting a problem

Attach `BepInEx/LogOutput.log`, and say which map you were on and which settings you changed.

## Build it yourself

You need the .NET 10 SDK or newer. Both versions use the same code, what differs is behind `#if SPT41`. Inside the code the mod still has its first name, DynamicLights.

**For SPT 5.0.1,** started at least once, so that `BepInEx/interop` exists. In this folder:

```
dotnet build -c Release -p:GameDir="C:/SPT/" -p:DeployDir="out/"
```

**For SPT 4.1.6 and 4.1.7,** started at least once, so that SPT has prepared the game files. In this folder:

```
dotnet build SPT-4.1 -c Release -p:GameDir="C:/SPT/" -p:DeployDir="out/"
```

Replace `C:/SPT/` with your SPT folder and keep the slash at the end. `BetterMuzzleFlashAndTracers.dll` is then in the folder `out`, for 4.1 in `SPT-4.1/out`. Without `DeployDir` it is copied into the game.

## How the code is organised

The zips on the release page are built from exactly this code. Nothing is minified or obfuscated.

| File | What it does |
|---|---|
| `Plugin.cs` | Start of the mod, settings of the muzzle flashes, what runs every frame |
| `Visuals.cs` | Settings of the tracers and hits, and which methods of the game they are attached to |
| `Menu.cs` | Order of the settings in the F12 menu, and which are advanced |
| `Notice.cs` | The short line of text on the screen when you press a key you set |
| `Game.cs` | The few places where SPT 4.1 and 5.0 need different code |
| `MuzzleGlow.cs` | The light of muzzle flashes |
| `GunShadow.cs` | No shadow of the muzzle brake and other close parts in the flash |
| `Reach.cs` | Shadows for shots further away than the game draws them |
| `TracerGlow.cs` | The light of tracers, and drawing them |
| `TracerShape.cs` | The round shape of a tracer and that of the game: only math |
| `TracerStreak.cs` | The shape of the look Cinematic: only math |
| `TracerIgnition.cs` | How a tracer grows to full brightness after the muzzle: only math |
| `TracerBurnout.cs` | The flicker after a bounce and how a tracer goes out: only math |
| `TracerEnds.cs` | Lets the streak arrive when the bullet has already landed |
| `TracerSame.cs` | Same size and brightness for every caliber: only math |
| `TracerKind.cs` | Which kind of round a tracer is |
| `Shadows.cs` | Shadows in the light of tracers |
| `TracerHit.cs` | A tracer hits something: flash, sparks and light |
| `HitShape.cs` | What such a hit looks like over time: only math |
| `GameSparks.cs` | The game's own sparks, in the color of the tracer |
| `MetalLight.cs` | The white flash of the game on metal |
| `Others.cs` | Checks whether TraceSix is installed |
| `HollywoodFx.cs` | Only with Hollywood FX: whose muzzle flash light is used |
| `HollywoodGraphics.cs` | Only with Hollywood Graphics: paints the glow of the look Cinematic |
| `OldSettings.cs` | Carries settings of older versions over to the new names |
| `TracerShowcase.cs` | The tracer showcase: test rounds without a gun |
| `Walls.cs`, `Bodies.cs`, `LampShare.cs` | Only with TraceSix and its ray tracing: walls and people stop the light |

Methods that the mod attaches to the game have parameters such as `__instance` and `__0`. Harmony, the library that attaches them, requires these names.

## License

MIT, see LICENSE.txt.