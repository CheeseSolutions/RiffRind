# Cleanup 4: names, structure and instrument readiness

Branch `cleanup-4` (2026-11-30, on top of `cleanup-3`), asked for by the user. Two things were left after cleanups 1–3:

- **Names and structure.** `RiffRind.Game` held two unrelated things, "Audio" meant three things, "Engine" didn't say
  what it is an engine of, and the solution was five flat folders.
- **Other instruments.** Everything was written for a guitar or bass. The next instrument is most likely a keyboard
  over MIDI. This is prep work only: no keyboard code, no MIDI.

The decisions are in [ADR 0019](../../docs/adr/0019-instruments.md); the map of projects in [ADR 0011](../../docs/adr/0011-project-structure.md)
is rewritten with the new names. There are eight packages, each one commit.

Guitar code is called **Guitar**, bass included (user's decision: precise names instead of a made-up family name).

## What guards it

Captured before package 1 and compared after every package (`~/.cache/riffrind/cleanup-4/capture.sh` and `compare.sh`):

- `Takes --dump` over the sample songs and every lesson chart: byte-identical.
- `Takes --fingering --score` and `--check`, `--theory --progressions`, the `--synth` WAV of Hurricane: identical.
- `rrbench render` effect hashes: identical.
- The 467 stills of `tools/RiffRind.Shots` (the catalog and every lesson figure): none changed. Pictures are compared
  with a 1 % tolerance, because 30 of them differ by sub-level noise between two runs of one build.
- All test projects pass.

After packages 6 and 7 the app was started on a scratch configuration, next to a build of `cleanup-3`: main menu,
settings, profiles, tuner, learn, a lesson's read and try steps, the reference, the setup's guitar step, practice and
play (engine on, muted) are pixel-identical. Gear, Studio and Songs differ only by what is listed under "Visible".

## The packages

1. **Names and structure.**
   - The real-time engine is `RiffRind.Audio.Engine` (`.Abi`, `.Core`, `.InProcess`, `.Native`; the library stays `riffrind_engine`).
   - The device backends are `RiffRind.Audio.Devices` (`.PipeWire`, `.Jack`, `.Windows`, `.CoreAudio`).
   - `Audio.Sources` is `Audio.Files`. `Hosting` is `Audio.PluginFormats`.
   - `Game` is split into `Charts` (what a chart means) and `Play` (a song being played).
   - `Songs.Audio` is split into `Synth` and `Songs.Alignment`.
   - `RiffRind.slnx` has nested folders: Audio (Engine, Devices, Plugins), Music, Formats, App, tests mirrored.
   - The native engine was republished and ran muted on the cable; WASAPI shared ran under Wine.
2. **Song model.**
   - `Part` is any instrument's part; `Songs.Guitar.GuitarPart` (was `Track`) has strings and frets. `Note` is `GuitarNote`, `Song.Tracks` is `Song.Parts`.
   - `Instrument` is data: an id and a kind. Guitar and bass are both of the kind `Guitar`.
   - `Music.Guitar` holds tunings, fingerings, voicings, scale shapes and the hand. The root of Music is theory in pitches.
   - **Bug fixed:** the retimer copied a track's fields by hand and lost the scale a lesson's part carries. A part now retimes itself (`Part.Retimed`).
3. **Charts.**
   - `PartNote` / `PartChord`: a part's notes and named chords as anything hears them. A guitar part works out ties per string, slide ends and harmonic nodes in one place (they were split between the track, the detection plan and the aligner).
   - `Chart` (notes as heard, beats, sections, onsets, groups, holds, theory) and `GuitarChart` (strings, frets, hand positions, fingering, hands, picking).
   - `ChartTheory` names keys, chords, numerals, progressions and scales from pitches; `GuitarTheory` adds where a passage lies on the neck and the arpeggios.
4. **Play, Analysis, Synth.**
   - `INoteJudge`: what `PlayDetection` tells which groups and holds come up, and gets verdicts from. `AudioNoteJudge` is the guitar's (tap, detector, sample times, the take's WAV).
   - Charts no longer references Analysis.
   - `Analysis.Guitar`: `GuitarProfile`, `PluckAnalyzer`, `OpenStringDetector`, the technique meter.
   - `PartSynth.Render(Part)` picks the voice; `GuitarSynth` is the plucked string, unchanged.
5. **AppCore.**
   - A gear is what it is, how it reaches the computer (`AudioInput`) and what is set up on it (`GuitarSetup`). A seat carries its engine input.
   - `ViewSettings` keeps what every view has; the highway's and tab's switches are `GuitarViewSettings`. `Profile.Guitar` holds the hand, guitar navigation and colour-blind strings.
   - `Instruments`: one table per kind of instrument (`InstrumentSupport`, `GuitarSupport`).
   - `ChartFactory` prepares any part. AppCore's files are in folders.
6. **Views, Ui, App.**
   - `IChartView`; everything of the guitar's in `Views.Guitar`, `Ui.Guitar`, `Screens/Guitar`, `Panels/Guitar`.
   - `InstrumentUi`: per kind, the views of a part, the Gear screen's section, the setup's step.
   - Seats have their own colours (`Theme.Seats`; the same four as before).
7. **Learn.**
   - `LessonContext` is what every instrument's lessons need; `GuitarContext` adds the tuning and the hand.
   - `ChartBuilder` writes pitches and chords; `GuitarChartBuilder` adds strings, frets, fingers and techniques.
   - A lesson says who it is for (`Lesson.For`). The Learn screen offers the lessons of the seat's kind.
   - Lesson progress is kept per kind of instrument.
8. **Proof and docs.** A test-only instrument (`tests/Shared`: a part of pitches, a judge that is told what was
   played) goes through chart, theory, wait mode, judging in time, retiming, and the lessons for any instrument
   (`AnyInstrumentTests` in Play.Tests and Learn.Tests). It found one leak at once: the lesson for any instrument
   still asked for the guitar's context in one place.

## Visible

- **Settings files changed shape** and are not migrated (standing decision until the first stable release).
  - `machine.json` is at version 5. An older file keeps its devices, buffer size, folders and offsets and **loses its gears**: a Real Tone Cable gets a new one by itself; tuning, neck, tone and calibration of a gear are set again.
  - A profile keeps its name, its songs' parts and its progress. Its **view and hand choices** (left-handed, low string on top, ghost hands, hand size, guitar navigation, colour-blind strings, …) moved into `Guitar` blocks and are back at their defaults.
  - Lesson progress kept by lesson id alone is read as the guitar's.
  - The song library and the learn index are scanned again once.
- The Gear screen shows the tone above the tuning (the instrument's own rows come after the common ones).
- Sentences that aren't about a guitar say "instrument": "No instrument is plugged in", the Studio's help, the
  pedalboard's input, the record modes, the setup's sound step, the Gear screen's "Input".

## Not done, and what still assumes a guitar

Deviations from the plan, kept deliberately small rather than guessed:

- **Only lesson E1.1 is for any instrument.** The plan had T2, T6, E1–E4 and the reviews rewritten on pitches. Their
  words, figures and answers speak of strings, necks and chord boxes ("the open {low} string", a neck with a root
  dot, "play the upper note"), so rewriting them changes lessons the user hasn't reviewed yet. They are marked as the
  guitar's. The figures (`NeckFigure`, `TabFigure`, `ChordFigure`) and the played answers (`PlayNote.Where`,
  `PlayChord.Shape`) stay in Learn's model.
- **`SongFacts` (the learn index) is the guitar parts' facts**; other parts are left out. A lesson context says whether
  a part fits (`LessonContext.Fit`), so the index has no bass checks of its own.
- **No finger per note on `Chart`.** The plan had it as the one agnostic piece of the hands; nothing reads it yet.
- **The whole technique meter is in `Analysis.Guitar`**, not only its guitar meters: all of them measure a string.
- **`Gui.ChordDiagram` and `Gui.Fretboard` are still members of `Gui`** (partial class files in `Ui/Guitar`): a widget
  is called on the `Gui`.
- **Views references Play** (for `NoteResults`); the plan had it on Charts only.
- **Services address inputs by seat number** (tones, auditions, recording, tuner, note listener): a seat's `Input` is
  its index today. A gear without an audio input needs these to ask the seat.
- **The guitar is still the default in places**: `Part.Instrument` defaults to it, someone watching without a gear
  sees a guitar's default part, an unknown instrument id reads as a guitar, the Reference is a guitar's.
- **Guitar navigation, the wake gesture, the latency test by strumming, the tuner and tune-up** are the guitar's and
  are reached directly, not through the table. `InstrumentSupport.TuneUp` is the seam for "what to check before a song".
- `InstrumentKind` has one member, so the dispatch tables can't be tested with a second kind; the test instrument
  proves the common types, not the tables.

## Not checked

- **Nothing was heard.** The synth output and the effects are bit-identical, and the engine ran muted.
- **Live judging was not played with a guitar.** In the muted run the judge heard silence and marked the same miss as
  the old build.
- `EffectTests.Processing_does_not_allocate` failed twice in the parallel run of all tests, on a different effect each
  time (lofi, rotary), and passes alone and in most full runs. Dsp is untouched by this branch.

## For the keyboard milestone

Listed in PLAN §9b: MIDI device input, note events to CLAP/VST3, instrument plugins and a sound source ahead of a
chain (engine ABI 12, with a latency spike first: key press → sound ≤ 10 ms); the keyboard's part, chart, view and
hands; importers reading what they drop today (piano staves, RB3 `REAL_KEYS`, the sung pitch); a vocal part.
