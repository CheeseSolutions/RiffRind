# Fretbuzz

Digital guitar amp/effects + learning/game app (Rocksmith-like). **Read `docs/PLAN.md` first.** It holds every agreed decision, the architecture, the spikes (S1–S6) and the milestones (M0–M13).

## Non-negotiables
- **Lowest possible audio latency drives every decision.** Target ≤ 10 ms round trip, excluding the output device's own latency.
- The audio thread never allocates, locks, logs or does I/O. Analysis (tuner, note detection) runs off the audio thread.
- Dependencies are **permissive only** (MIT/BSD/Apache/zlib/MPL). Fonts may also be SIL OFL (user's decision, 2026-11-16). GPL projects are reference only. The project itself is MIT.
- .NET 10 on CoreCLR (JIT + ReadyToRun) so C# plugins can load. Whether the DSP core is managed, an isolated NativeAOT lib or native is decided by spike S1.
- Platforms: Linux (primary dev machine: Fedora, PipeWire), Windows, macOS (stub only, no hardware).
- Instruments are data (string count, tuning): 4–8 strings, bass, left-handed.
- Never commit Rocksmith decryption keys. Users provide them.

## Workflow
- One branch per milestone/spike group (e.g. `m0-spikes`, `m1-passthrough`). The user verifies before merging into `main`.
- Claude handles commits. The user adds remotes (GitHub + Codeberg) when needed. Don't push unless asked.
- Hardware: Rocksmith Real Tone Cable as input, a separate output device. Ask the user to plug in the cable when a hardware test is needed.
- Spike results go to `docs/spikes/Sx-*.md` with measured numbers. Big decisions get an ADR in `docs/adr/`.

## Current status
M0, M1 (pass-through) and M2 (tuner) merged into `main` (2026-11-16), all verified by the user.
M3 merged into `main` (2026-11-16): engine ABI v3 (up to 4 inputs, per-consumer frame-aligned taps), `DriftCompensator`, WASAPI exclusive (+ opt-in shared) and ASIO backends, CoreAudio stub. Linux parts verified; WASAPI also ran under Wine (shared only). **Windows verification postponed by the user**: the backends are unverified on real Windows (PLAN §9c, `docs/M3-cross-platform.md`). Remind the user when a Windows-related milestone comes up.
M4 merged into `main` (2026-11-16), verified by the user: `Fretbuzz.Dsp` (13 effects, oversampled drives), per-input chains swapped by reference (ADR 0005), ABI v4, Pedalboard tab, presets. See `docs/M4-effects.md`. The user runs 128 frames: 64 crackles when the USB input drives the PipeWire graph (PLAN §9c).
M5 merged into `main` (2026-11-16), verified by the user with TONE3000 captures + IRs: S3 (C# NAM port; engine is x86-64-v3, ADR 0006), NAM A1 + A2 + SlimmableContainer (TONE3000's current format), amp/cab blocks, IR convolver, model/IR library folders (`~/.config/fretbuzz/models`, `irs`), DSP meter. See `docs/M5-amp-cab.md`.
M5b merged into `main` (2026-11-16), verified by the user: record bar (DI / processed / both, sample-aligned float WAVs, `~/Music/Fretbuzz`), `TakeRecorder` in `Fretbuzz.Analysis.Recording`, probe `--record <folder>`. Processed is recorded before master volume (user's choice). Re-amping from the DI is a later item. See `docs/M5b-recording.md`.
M6 merged into `main` (2026-11-16), verified by the user (sample plugins, both modes, hot reload): C# plugin API. `Fretbuzz.Sdk` (+ FB0001 analyzer), `Fretbuzz.Plugins` host (collectible ALCs, hot reload, isolated worker with rtkit priority or inline), engine ABI v5 bridges (ADR 0007), sample plugins + `samples/install-plugin.sh`, `dotnet new` template. See `docs/M6-plugins.md`.
M6b merged into `main` (2026-11-16), verified by the user with real plugins: CLAP + VST3 hosting inside the engine (ADR 0008, ABI v6), editors (X11/Win32), scanning in child processes, state in presets. See `docs/M6b-native-plugins.md`.
M7 merged into `main` (2026-11-16), verified by the user with a real Rocksmith CDLC (keys extracted from Rocksmith2014.NET's source into the key file) and a Guitar Pro 4 file: `Fretbuzz.Songs` (song model, ADR 0009), importers for Rocksmith PSARC/SNG/XML (own reader, keys from `~/.config/fretbuzz/rocksmith-keys.json`), `.wem` audio (ww2ogg port + NVorbis), Guitar Pro/MusicXML (alphaTab), RB3 Pro Guitar MIDI; song library + Songs tab. See `docs/M7-songs.md`.
S5 merged into `main` (2026-11-16), accepted by the user: SDL3 (ppy.SDL3-CS) + OpenGL 3.3 + StbTrueTypeSharp + own ImGui backend chosen; both stacks passed the user's interactive test, SDL3 wins on vsync control (GLFW can't disable vsync on NVIDIA Wayland), X11 fallback and maintenance. See `docs/spikes/S5-rendering.md`, ADR 0010. Open: font license (OFL isn't on the dependency list).
M8 in progress on branch `m8-renderer`. Stages: (1) dev app on SDL3 via `Fretbuzz.Render` (ImGui backend, ImGui.NET 1.91: Text/TextDisabled/SetTooltip are printf-formatted, so a literal % must be %%), (2) song playback mixed inside the engine (user's choice) with a song clock: done, ABI v7 `SongStream` (shared memory, try-only consumer flag), `SongPlayer` feeder + `StereoResampler` in `Fretbuzz.Songs.Playback`, transport in the Songs tab, (3) 3D highway from real songs: done, `Fretbuzz.Views` (`ChartData` built once per track, `HighwayView` allocation-free per frame, drawn into an MSAA `RenderTarget`), Play tab + `SongSession` shared with the Songs tab, `SilentClock` for songs without audio, Noto Sans (OFL) in `third_party/fonts`, app flag `--seek <s>`. GL objects must be released before the window (`ReleaseGraphics`), else a segfault at exit, (4) tab + technical tab views, left-handed, string count, view settings: done, `TabView` (plain: time-spaced tab in string colors; technical: rhythm stems/beams/rests from `Rhythm`/`Onset` in `ChartData`, fingerings, P.M./let-ring spans, bends, slides, h/p arcs, vibrato), view modes highway / tab / technical / highway + tab (V cycles), `ViewColors` anchored on the low string (bass matches guitar), `ShapeBatch` for 2D. `ViewSettings` uses `set`, not `init`: the settings JSON source generator zeroes missing init-only properties, (5) A/V latency calibration.
- Engine: isolated NativeAOT library (ADR 0001), PipeWire backend + JACK fallback (ADR 0002), ImGui dev window (ADR 0003; S5 chose SDL3 + OpenGL 3.3, ADR 0010, so the dev app moves to SDL3 in M8), Windows clock handling (ADR 0004). See `docs/M1-passthrough.md`.
- Windows code can be smoke-tested here under Wine 11: `dotnet publish tools/Fretbuzz.Probe -r win-x64 --self-contained`, run with a scratch `WINEPREFIX`, `--backend wasapi --shared` (Wine refuses exclusive mode).
- NativeAOT links with gcc here (no clang). The ILCompiler pack is pinned to 10.0.15 because of an advisory on Fedora's 10.0.13.
