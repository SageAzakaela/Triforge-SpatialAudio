# Validation — Spatial Audio 0.5.0

Checked December 30, 2026 on Windows with .NET 9 and TriForge API 14.41. The installed runtime reports **TriForge 1.12.0**. All gameplay checks used disposable profiles, with a locally supplied asset file; no playing save was used.

## Automated checks

Production and private probe builds: zero warnings, zero errors. The console suite passes **69 checks**, covering distance-driven cadence, idle/wall/airborne/teleport suppression, creature selection, coordinate wrap, actual left/right rendered energy, distance attenuation, effects mute, reset, bounded crowds, distinct dry/cave/palace reverb, the heart high-pass, cue exclusions, short-fanfare handling, voice ducking and all 48 finite/bounded PCM files.

## Runtime evidence

The game loaded Spatial Audio 0.5.0 with Moonlit Voices 1.12.0, Link Movement 1.1.2 and a local adaptive soundtrack mod. The separate Moving Sword 0.1.0 mod reported its existing unsupported-game-build warning and disabled its own moving-slash feature; Spatial Audio raised no processing exception.

- Scripted Link input and nearby moving creatures produced 3 Link steps and 12 creature steps; the positional mixer consumed all 15.
- Counts stayed unchanged during idle and airborne phases. A flying Keese was excluded.
- Live tile queries returned Grass for tall grass and named native grass, Water for shallow water, Ice for ice, Stone for the named native path, and Wood for a custom rectangle.
- All four public sound buses opened. Footstep peak was 0.184 or lower. The outdoor reverb amount was zero; the forced cave preset smoothly reached approximately 0.166 during the observed interval.
- A low-health pulse processed 18,375 sample frames. Music processing ran, a cue echo produced a nonzero return, and Moonlit Voices played seven clips with seven voice notifications and a measured music dip near the default 18%.
- A 30.02-second stereo capture at 44.1 kHz had peak 0.404 or lower and **zero clipped PCM samples**. This is one controlled scene, not a guarantee about every mix or third-party audio pack.
- Occupying all four bus slots caused the processors to report unavailable and left the game running. Four additional Link steps successfully used dry file playback while the custom mixer count stayed unchanged. No other mod's bus was closed or stolen by the production code.

The official packer accepted the production assembly without any internal API reference. Package inspection confirmed all 48 WAVs, credits, provenance, surface configuration and documentation. The catalogue's local validator passed. The package has no icon/banner/screenshots, which are optional presentation warnings.

The private probe source is in `tests/runtime`. Its generated waveform is a diagnostic signal, and its captured game audio, test profiles, saves and screenshots are not distributed. Only the actual mod DLL, edited licensed footstep assets and documentation go into the release package.

## Remaining limits

These checks establish functioning paths and measured output, not a human listening judgment. Long sessions, every enemy animation, every soundtrack, all maps, multiplayer and different hardware have not been exhaustively tested. Terrain fallbacks are heuristics on generic tiles; map authors can provide overrides. Exact spatial processing covers new footsteps; native game effects keep their stock pan. The public music feed leaves native chip echo untouched, and compatibility with another insert-processing mod depends on its own behavior.

Publication requires the catalogue maintainer's source review, trial and merge. Passing local validation does not itself list the mod in Browse.
