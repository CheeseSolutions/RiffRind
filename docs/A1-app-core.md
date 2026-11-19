# A1: the application layer

Branch `a1-app-core`, 2026-11-18. First milestone of the app shell (ADR 0012). Nothing visible or audible changes.

## What it does

- New project `Fretbuzz.AppCore`: `AppPaths`, `MachineSettings`, `PlayerProfile`, `SettingsStore`, `PresetStore`,
  `EngineSession`, `ToneService`, `AppHost` (see ADR 0012 for what each is).
- The developer UI is re-hosted on it: every panel takes an `AppHost`.
- Settings are split into `machine.json` and `profiles/player1.json` (one per input). Your `settings.json` is read
  once and left untouched.
- `fretbuzz --config <folder>` replaces `--settings <file>`: the whole configuration folder moves, not one file.

## Checked here

- 436 tests, all passing (19 new in `Fretbuzz.AppCore.Tests`: settings round trips, migration of version 1 and 2 files,
  repair of hand-edited files, a player per input, the engine session against a fake engine, presets).
  `Fretbuzz.App.Tests` is gone: what it tested moved to AppCore.
- With a copy of the real settings in a scratch configuration folder: the Play, Pedalboard and Audio tabs are
  byte-identical to screenshots taken before A1 (in-process and native engine).

## To verify (with the cable plugged in)

This is also the hardware check of `review-cleanup`, which was merged without one.

1. Start the app: your devices, chain, tuning, view settings and last song are there (`machine.json` and
   `profiles/player1.json` appear next to `settings.json`).
2. Audio tab: Start/Stop; change the buffer size while running (it restarts by itself); change the output device;
   move the gain and volume sliders; mute.
3. Pedalboard: add, remove and reorder blocks, turn knobs, bypass, load and save a preset; an amp model and an IR;
   a real CLAP or VST3 plugin with its editor; restart the app and check the chain and plugin state came back.
4. Tuner: it mutes the output while open (if set) and unmutes on leaving; change the tuning.
5. Record a take (DI + processed); change the buffer size during a take: the take stops with a message.
6. Play a song with detection; record a take in the Play tab.
7. Calibration: an audio test with the guitar (your guitar is silent during it and audible again afterwards).
