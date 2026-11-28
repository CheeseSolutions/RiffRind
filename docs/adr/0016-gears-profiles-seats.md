# ADR 0016: Gears, profiles and seats; tones as a library

- Status: accepted (2026-11-19, planned with the user); built on branch `f1-flows`. Replaces "Players" and "Song
  tones" in [ADR 0012](0012-app-shell.md) ("player k plays input k", a tone per player profile).
- Context: the shell grew screen by screen. The user laid out the flows the application should be built around
  ([flows.md](../flows.md)): a hub, Play, Studio, Tuner, Profiles, Gear, Settings, several people playing at once.
  The old model had one record per input that mixed the human (view, strictness), the instrument (tuning,
  calibration) and the sound (the chain).

## Decisions

| Topic | Decision |
|---|---|
| Gear | An instrument on an input: device + channel, gain, guitar or bass, tuning, its tone outside songs, the detection calibration. In `machine.json`. Several may share an input; one is in use, the others on standby |
| Automatic gears | A device whose id or description names Rocksmith / Real Tone gets a gear by itself. Everything else is added by hand |
| Profile | A human: name, view, left-handed, strictness, guitar navigation, colour-blind palette, the last part per song. One file each in `profiles/` |
| Seat | A plugged-in gear with a profile; seat k is engine input k; up to four. Worked out by `SettingsStore` from the gears and the device list (`EngineSession` lists devices every two seconds). Frozen while a song is played |
| Exclusive profiles | A profile sits on one seat. A gear remembers its profile; a new gear gets a free one or a new "Player N". Assigning a taken profile swaps |
| No input | The engine runs with zero inputs (output chosen is enough): songs can be watched and previewed without a guitar |
| Tones | `ToneLibrary`: built-in tones plus one file per own tone in `tones/`. Every edit is stored at once (written half a second later). An own tone named like a built-in one stands in for it |
| What a seat plays | First match: the tone tried in the Studio, the song's tone, the gear's tone, the machine's default tone ("Clean") |
| Tones of songs | Chart tone → library tone, per song and track, in `machine.json` (not per profile) |
| Tuner state | A gear remembers the tuning the tuner last found it in (`Tuned`, `TunedCents`); the tuner before a song shows only when the part needs another |
| Song session | `SongSession.Parts`: a track and chart per player. `PlayDetection`, `SongTones` and the views are per part |
| Practice | `SongSession.Speed` and `Loop`; `TimeStretcher` (phase vocoder with identity phase locking) in the song feeder thread, so nothing changes in the engine |
| Latency | Stays per output. The strum calibration measures the whole loop; the cable's share is the same for every output |
| Compatibility | None until the first stable release: `settings.json` migration is deleted; an old `machine.json` keeps what still has the same name (output, buffer, offsets) |

## Consequences

- `PlayerProfile`, `InputDevice`, `PresetStore`, `LegacySettings`, `IPlaySettings`, `RecordScreen`, `SongListScreen`
  are gone; `Profile`, `Gear`, `Seat`, `ToneLibrary`, `ISessionSettings` / `IPlayerSettings`, `SongsScreen`,
  `StudioScreen`, `ProfilesScreen`, `GearScreen`, `TuneUpScreen` take their place.
- A seat appearing or leaving restarts the engine (its inputs change). That is why seats are frozen during a song.
- `ToneEditor` edits a named tone and sends values to every input playing it. Parameters of CLAP/VST3 plugins are
  set on the instance that is shown only; the other inputs get them when their chain is next built.
- The time stretcher smears sharp attacks at low speeds (no transient handling yet).
- Added after the flows (2026-11-19): `Song.Lyrics` (Rocksmith vocals, PSARC and XML) with `LyricLines`;
  `ChordGuesser` + `ChordListener` and `IntonationScreen` in the tuner; `PlayDetection.WaitForNotes`; speed-up
  after a good round; `ProgressStore` (`progress/<profile>.json`); `GuitarWake` (guitar controls sleep and wake).

## Amendment (2026-11-28): the neck's look is the gear's

How the neck looks on the highway (shape preset or custom measures, thickness, frets) is saved with the gear
(`Gear.Neck`, `NeckSettings`), not the profile: it is the instrument's. The profile keeps what is the human's:
handedness, string order, which way the neck faces, what is switched on. See `docs/look-settings.md`.
