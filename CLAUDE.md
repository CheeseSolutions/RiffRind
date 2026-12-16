# RiffRind

@.claude/suite.md

Digital guitar amp/effects + learning/game app (Rocksmith-like). **Read `docs/PLAN.md` first.** It holds every agreed decision, the architecture, the spikes (S1–S6) and the milestones (M0–M13).

## Non-negotiables
- **Lowest possible audio latency drives every decision.** Target ≤ 10 ms round trip, excluding the output device's own latency.
- The audio thread never allocates, locks, logs or does I/O. Analysis (tuner, note detection) runs off the audio thread.
- Dependencies are **permissive only** (MIT/BSD/Apache/zlib/MPL). Fonts may also be SIL OFL (user's decision, 2026-11-16). Art and icons may also be CC0 or CC-BY with credits (user's decision, 2026-12-08; `docs/ui-assets.md`). GPL projects are reference only. The app is GPL-3.0-or-later with a plugin exception (`PLUGIN-EXCEPTION.md`); `RiffRind.Sdk`, the plugin template and the samples are MIT.
- .NET 11 (CheeseSolutions.Sdk; CheeseHub standards in `../CheeseHub`) on CoreCLR (JIT + ReadyToRun) so C# plugins can load. Whether the DSP core is managed, an isolated NativeAOT lib or native is decided by spike S1.
- Platforms: Linux (primary dev machine: Fedora, PipeWire), Windows, macOS (stub only, no hardware).
- Instruments are data (string count, tuning): 4–8 strings, bass, left-handed.
- Never commit Rocksmith decryption keys. Users provide them.

## CheeseHub (the suite)
The suite's rules for working here (git and GitHub, the checks before pushing, CI, releases) are in
`.claude/suite.md`, imported above; RiffRind's migration checklist is `work/migrations/riffrind.md` in the hub.
CI also runs the tests on Windows and the publish.
- Tests: `dotnet test` (xUnit v3 on Microsoft.Testing.Platform), one suite: `dotnet test --project tests/RiffRind.X.Tests`.
- Packages: `dotnet cheese package -r linux-x64 --version 0.1.0` (AppImage, deb, rpm, tar.gz, Velopack); a publish for a
  RID builds the NativeAOT engine for it (`PublishNativeEngine` in `Directory.Build.targets`). Nightlies and releases
  come from `.github/workflows/nightly.yml` / `release.yml` (the hub's reusable workflows).
- Exceptions to the suite standards are in `cheese.json` with their reasons (JIT app, analyzer TFM, the MIT Sdk, ...).

## Code qualities (see `docs/code-quality.md`)
- One source of truth per rule: search for the existing formula, threshold, curve or table before writing one, and merge copies as soon as you find them.
- What is drawn, heard and judged reads one model of a note (bend, slide, vibrato, fingering).
- Layers decide only what is theirs (ADR 0011): Views and App draw and word things, AppCore and Game decide, Music holds pure rules.
- Use structure, not strings. Words are whole-sentence templates. Constants have names.
- **Refactor instead of case-bashing.** When a function gains a third special case, a condition sprawls, a rule diverges between places, or the same mechanism gets a second report, redesign it: name the concept, give it one home, split it into passes, prove nothing else changed (dump, stills, effect hashes).
- More realistic models go in beside the classic one as options, with the default unchanged and both measured.

## Workflow
- The repository is `github.com/CheeseSolutions/RiffRind` (an older clone may still have the Codeberg remote: push to GitHub).
- Hardware: Rocksmith Real Tone Cable as input, a separate output device. Ask the user to plug in the cable when a hardware test is needed.
- Spike results go to `docs/spikes/Sx-*.md` with measured numbers. Big decisions get an ADR in `docs/adr/`.

## Current status
The full log, milestone by milestone, with what the user checked and what was never heard or seen: `docs/history.md`.
Add new entries there; keep here only what a session needs to know.

**Built and merged into `main`** (only `main` is kept, locally and on GitHub): the audio engine (ABI 12; isolated
NativeAOT library, PipeWire + JACK, WASAPI/ASIO unverified on real Windows), effects, NAM amps and IRs, C# + CLAP +
VST3 plugins, song import (Rocksmith, Guitar Pro/MusicXML, RB3, MIDI), the shell and all player screens, detection
and wait mode, practice, theory labels, Learn (125 lessons), ghost hands for guitar (fingering plan, picking hand,
string forces) and keyboard (first round: the computer's keys stand in for a MIDI keyboard).
**The tremolo bar** is merged (`docs/whammy.md`: a real arm, Strat or Floyd by a gear setting, and a measured grip; `Shots --check`'s three bar counts must stay 0; seen in stills only, not heard or played).
**The UI face-lift** is merged (`docs/ui-facelift.md`: the Tolex look, rows / tool rows / list tools / page tabs / confirm dialogs, the recorder and the folder browser; seen in stills only, nothing clicked or heard).
**The keyboard staff** is merged (`docs/keyboard.md` "The staff": sheet music as the keyboard's second view, V steps Lanes / Staff / both, glyphs from Bravura; the user: "looks good"; ties, the source's note values and rests, voices and pedal marks not written yet).
**The highway's look** is merged (`docs/highway-look.md`: light, materials, rounded gems and keys, verdict effects, "Notes glow"; the user: "Looks good"; leftovers under "Not done"; the GPU's time for a 4K highway with the hands is 33 to 45 ms, measured for the first time and not caused by it).
**Cleanup 5** is merged (`work/milestones/cleanup-5.md` §6 lists what it left open). Hurricane's jerk at 43.4 s is fixed and seen by the user (`work/milestones/cleanup-5.md` has the trace and the numbers).

**The fresh-eyes review** (`work/milestones/P4-fresh-eyes.md`, 2026-12-14): where the UI, the gestures and the assets fall short, in seven packages, all merged (#23 to #29); what each left out is in its section. The user went through its list "To check by hand" (2026-12-16: "Almost all good"); "Amp + cab" by ear and a direction for the imagery are still open.

**After the hand check** (`work/milestones/P5-song-page.md`, 2026-12-16): four packages from what the user found. 1 (a run
has no seeking, the summary by section), 2 (the pause menu in two groups, nothing hidden), 3 (the song page,
`SongOutline` + `SongPageScreen`) and 4 (from a song to its lessons, `LessonsAbout` + `SongLessons`) are merged (#32 to
#35); seen in stills only, each package's list to check by hand is in the file and unchecked.

**Released:** 0.4.0 (2026-12-16) has everything above; what each release holds is in `CHANGELOG.md`.

**Where things are** (ADR 0011 has the map): `Music` (pure rules; `Music.Guitar`: `HandReach`, `FretHand`,
`NeckShape`, `StringForces`), `Songs` (`Song`, `Part`, `GuitarPart`/`GuitarNote`, `KeyboardPart`), `Charts`
(`ChartFactory.Make`, `GuitarChart`, `Guitar/Hands`: `FingeringPlanner`, `HandIntent`, `HandMotion`, `Plucking`,
`HandLoad`; `Keyboard`: `KeyHands`), `Play` (`SongSession`, `PlayDetection`, `INoteJudge`), `Views` (draw only),
`Body` (the hand's anatomy and solvers), `AppCore` (decides: `AppHost`, `SettingsStore` + `Roster`, `PlayRun`,
`EngineSession`, `ToneService`), `App` (screens draw and word), `Ui`, `Render`, `Audio.Engine*`, `Audio.Devices*`,
`Dsp`, `Plugins`, `Formats.*`, `Learn`, `Synth`, `Analysis`. Guitar code is called **Guitar** (bass included), keyboard
code **Keyboard**, each in its own namespace and folder per layer; one place per layer asks the kind of instrument
(`ChartFactory`, `PartSynth`, AppCore `Instruments`, App `InstrumentUi`).

**Model:** a gear is an instrument on an input (`machine.json`), a profile is a human, a seat is a gear with its
profile (seat k = engine input k; `Settings.Roster`). Tones are a named library; song tones and pick/fingers are kept
per song part (`MachineSettings.SongParts`, `PartKey`). A chart's own fingers and hand shapes win over the plan's.
Frets are drawn at a real neck's spacing by default. No backwards compatibility until the first stable release.

**After a change, prove it** (`docs/code-quality.md` §8): `scripts/prove.sh capture <name>` then
`scripts/prove.sh compare <name> [against]` (dump, fingering and keyboard listings, hand checks, effect hashes, 552
stills; `QUICK=1` skips pictures and hand checks). And by subject:
- Detection: `tests/RiffRind.Detection.Tests` (`RIFFRIND_UPDATE_BASELINE=1` after a deliberate change, commit the baseline).
- Fingering: `tools/RiffRind.Takes --fingering --sample tools/fingering-sample.txt --score`, `--lint`, `--check`, `--motion`, `--holds`, `--load`.
- Hands: `tools/RiffRind.Shots --only anatomy|frets|hands|facing|keys|learn`, `--song <file> --check` (out of shape,
  **off-fret must stay 0**, jerks, twitches, snaps), `--flicks`, `--at t1,t2`, `--jumps` (a frame's cost after a step in the song: no frame far above one of the song playing on). Look at small barres in stills
  (`--song <Hurricane> --at 171.55,173.78`), and at the user's exact moment before calling a hand fault fixed.
- Keyboard: `tools/RiffRind.Takes --keys <file|demo> --fingering [--list] [--score] [--lint]`, `--keys --sample tools/keys-fingering-sample.txt --fingering`.
- Screens: `RIFFRIND_SCREENSHOT=<file>` (writes a PPM) with `--screen <name>` and `--config <scratch folder>`;
  `RIFFRIND_KEYS=down,enter` scripts keys (it can change the scratch configuration).

**Gotchas:**
- The user runs 128 frames (64 crackles when the USB input drives the PipeWire graph).
- Release GL objects before the window (`ReleaseGraphics`). Settings records use `set`, not `init`.
- NativeAOT links with gcc on Linux (`Directory.Build.targets`). Unsafe code is opt-in per project.
- Windows code can be smoke-tested under Wine 11: publish `tools/RiffRind.Probe -r win-x64 --self-contained`, run with a scratch `WINEPREFIX`, `--backend wasapi --shared`.
- Flaky in the parallel run of all tests (pass alone): `EffectTests.Processing_does_not_allocate` and `OpenStringDetectorTests.Nothing_allocates_while_listening`.
- Test data outside the repo: `~/Music/RiffRind/Songs` (~875 Rocksmith `.psarc`, Guitar Pro files, `Keyboard/`), GuitarSet in `~/.cache/riffrind/datasets/guitarset`.

**Open, to remind the user of:** the Windows verification (at the packaging milestone); nothing since Effects 2 was
heard by ear (effects, synth, Learn sounds, the keyboard's voice); the picking hand, fingerstyle and the classical
style unseen in play; keyboard: `docs/keyboard.md` and `docs/keyboard-hands.md` §7 (MIDI devices, pedal, lessons, a
default tone, the PIG dataset was not downloaded); detection in quick passages, dyads and chord notes; the visual
pass (`work/milestones/P2-ui-pass.md` proposals wait for the user; the face-lift's leftovers: `docs/ui-facelift.md` "Not done"); PLAN §9b and §9c.
