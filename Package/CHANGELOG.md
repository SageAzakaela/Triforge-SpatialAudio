# Changes

## 0.5.0 — 2026-12-30

- Added 48 licensed terrain and creature footstep variants, driven by actual grounded movement.
- Added per-character footstep settings, a bounded positional mixer, distance coloration, hearing-radius fade and terrain overrides.
- Ported room acoustics and Juicy Mix from the earlier local native-hook prototype to supported API 14.41 sound buses.
- Preserved optional Moonlit Voices ducking and soundtrack selection ownership.
- Added repeatable DSP/cadence checks and an isolated game probe. No native game hooks or bundled runtime dependencies.

Precise positioning now applies to added footsteps; existing game effects retain their stock pan. Music processing uses the public dry feed, preserving native chip echo and existing music-pack transitions.
