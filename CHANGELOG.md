# Changes

## 0.5.1 — 2027-01-01

- Fixed Smooth music entrances restarting when an area or room changes while the same song continues. Reported by pokecraft38; reset cause identified by BeardBot.
- Location resets still clear room effects and old footsteps, while preserving music entrance progress, EQ, stereo, tempo and ducking. Full game resets retain their previous behavior.
- Added 12 regression checks through the actual music insert processor, including genuine track changes, music-pack file change serials, mid-fade travel, disabled entrances and short fanfares.

## 0.5.0 — 2026-12-30

- Added 48 licensed terrain and creature footstep variants, driven by actual grounded movement.
- Added per-character footstep settings, a bounded positional mixer, distance coloration, hearing-radius fade and terrain overrides.
- Ported room acoustics and Juicy Mix from the earlier local native-hook prototype to supported API 14.41 sound buses.
- Preserved optional Moonlit Voices ducking and soundtrack selection ownership.
- Added repeatable DSP/cadence checks and an isolated game probe. No native game hooks or bundled runtime dependencies.

Precise positioning now applies to added footsteps; existing game effects retain their stock pan. Music processing uses the public dry feed, preserving native chip echo and existing music-pack transitions.
