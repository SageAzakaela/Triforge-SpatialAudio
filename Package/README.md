# Spatial Audio

Little sounds that make the world feel alive: soft grass steps, crunchy gravel, wooden floors, water splashes, armored clinks, rattling bones and squishy slime movement.

**Version 0.5.1 · by Azakaela Redfire · TriForge API 14.41**

## What it does

- Adds movement-driven footsteps for Link and supported nearby enemies. Faster travel produces faster steps; standing still, pushing against a wall, teleporting and airborne movement produce none.
- Uses 48 edited, licensed one-shots across grass, dirt, stone, wood, sand, water, ice, gravel, slime, armor, bone and claw families. Consecutive steps avoid the same variant.
- Places enemy footsteps left/right relative to Link, reduces their volume with distance, softens distant high frequencies and fades the hearing boundary. A bounded mixer limits busy crowds.
- Adds smooth room acoustics: dry outdoors, a small-room preset, caves, palaces/large halls and dungeons. Sharp foreground sounds gently reduce the reverb return for clarity.
- Offers a quieter, high-passed low-health warning, subtle echoes on selected reward/menu cues, gentle music EQ, smooth music entrances and small music dips under cues and impacts.
- Estimates tempo when a steady rhythm is available. Tempo shapes echo spacing and recovery, with a manual fallback; gameplay and the original cue attacks are never delayed.
- Integrates with Moonlit Voices 1.12: its voice activity briefly lowers music, and its dialogue menu is reachable from Juicy Mix. Moonlit Voices remains a separate optional mod.

## Install and configure

Use the TriForge launcher's mod browser once the catalogue submission is accepted, or import the `.tfmod` from this repository's release. Enable **Spatial Audio** in your chosen profile and start the game.

For a manual installation, close that profile's game, back up its existing SpatialAudio folder, remove the old copy from `Mods`, then extract the package into `Mods/SpatialAudio`. Keep any existing `settings.json` from that mod folder. Do not leave both versions enabled. Never put ROM data or saves inside this mod.

Open the game's **Mods** menus:

| Menu | Main controls |
|---|---|
| Footsteps | Separate Link/enemy volumes and toggles, enemy hearing distance, terrain override |
| Spatial Audio | Stereo width, falloff, distant softness, reverb, transition time, global/per-place environment |
| Juicy Mix | Heart filter, cue echo, tempo, music EQ/level/width/entrances, cue/impact/voice ducking |

Defaults are restrained: Link steps 42%, enemies 28%, hearing distance 240 pixels, reverb 25%, cue echo 12%, music 90%. Lower footsteps before raising the game's overall volume if they dominate your mix.

## Terrain and creature coverage

Shallow water, tall grass and ice use the live tile behavior. Named native grass and Kakariko stone-path tiles have direct mappings. Other ground uses room/area context: caves use gravel, houses/shops use wood, other interiors use stone, deserts use sand, mountains use gravel; ambiguous outdoor ground falls back to dirt. The API does not name every visual floor, so this is not an exhaustive material map. Use the terrain selector or a surface override where the guess does not fit.

Slime-like creatures (Buzzblobs, Sluggulas, Popos and Octoroks) squelch; soldiers and troopers clink; Stalfos rattle; rats, crabs and selected hard-footed creatures tap; stone creatures thud. Humanoids such as Moblins use the terrain. Flying, ghost, unknown and offscreen creatures stay quiet. Enemies must be grounded, moving, nearby and on Link's floor. Native Pegasus Boots dash sounds stay in charge during the game's dash; ordinary walking and compatible movement-mod sprinting get the new steps.

For ambiguous or custom floors, edit `surfaces.json` in the installed mod folder and restart. Coordinates are world pixels; later matching rectangles win. `Floor: -1` matches either floor. Place keys are `Room.<decimal id>`, `Area.<decimal id>` or `World.<mod world id>`.

```json
[
  { "Place": "World.MyVillage", "X": 128, "Y": 96,
    "Width": 160, "Height": 64, "Floor": -1, "Surface": "Wood" }
]
```

## Compatibility and limits

This release uses supported public APIs only. It does not patch the game, replace soundtrack selections or take over another mod's sound buses. **Precise positioning applies to the new footsteps. Existing game effects keep TriForge's native pan**, with the room-reverb send added where appropriate. This differs from the older local 0.4 native-hook prototype.

All four processors need four free sound buses. If slots are occupied, affected processing remains unavailable; footsteps fall back to ordinary dry positional playback. The menus report availability and provide **Retry audio buses**. Mute/master-volume controls still belong to the game. Avoid stacking multiple EQ/insert mods on the same music feed: their additive corrections can interact.

Music-pack choices and crossfade behavior remain with the game and the pack. Smooth entrances start when the track or music-pack file changes; moving between areas or rooms with the same song preserves its current entrance progress. Smooth entrances are not a true crossfade between two native chip tracks; native chip echo also remains untouched. Tempo detection is an estimate and can fall back or choose a half/double tempo. Music width applies to file-based music, preserving the chip's native stereo presentation. The heart warning shares an effect ID with dialogue confirmation, so filtering is gated to a recent low-health cue during normal gameplay.

The original 0.5.0 release was tested with TriForge 1.12.0 / API 14.41, Moonlit Voices 1.12, Link Movement 1.1.2 and a local adaptive soundtrack pack. No music, voice clips, ROM, game graphics, saves or game binaries are included. Automated checks and a private in-game audio capture passed; long-session playtesting and headphone listening are still useful, especially on custom maps. See [VALIDATION.md](VALIDATION.md).

## Build

Install the .NET 9 SDK and a compatible local TriForge build. Point `TriforgeDir` at the folder containing its public API assemblies:

```powershell
dotnet build src/SpatialAudio.csproj -c Release -p:TriforgeDir="C:\Games\TriForge"
dotnet run --project tests/Tests.csproj -c Release -p:TriforgeDir="C:\Games\TriForge"
& "C:\Games\TriForge\Triforge.exe" --pack src/bin/Release/net9.0 --pack-assets Package --pack-out SpatialAudio-0.5.1.tfmod
```

Production references are not copied into the output. The optional `tests/runtime` probe is QA code: build/use it only in a disposable profile with Moonlit Voices. It moves actors and changes settings for repeatable checks; never install it in a playing profile. It is not in the release package.

Mod bridges offered by `SpatialAudio`: `VoiceActivity(float seconds)`, `RegisterRoomPreset(int room, string preset)`, `RegisterSurface(string place, int x, int y, int width, int height, int floor, string surface)`, `RegisterCreatureFootstep(int nativeSpriteId, string surface)`, and `PlayAt(string localPath, int x, int y, float volume)`. Calls return whether accepted. Creature registration opts in native type IDs, including custom actors that explicitly use that body; coordinate/material mappings remain the calling mod's responsibility.

## Credits and license

Code is MIT. The footstep recordings and their edited derivatives use the **Pixabay Content License**, not MIT. Full titles, authors, source links and licensing are in [Package/CREDITS.txt](Package/CREDITS.txt); the provenance manifest is [Package/asset-sources.json](Package/asset-sources.json). Samples are integrated into this game mod, not offered as a reusable stock-sound library. Do not redistribute them as a standalone sound pack.

Fan-made; not affiliated with or endorsed by Nintendo. No network access, telemetry or automatic downloads.
