# ADR 0019: Instruments

- Status: accepted (2026-11-30, planned with the user, built on `cleanup-4`; see [cleanup-4.md](../../work/milestones/cleanup-4.md)).
- Context: everything was written for a guitar or bass. The next instrument is most likely a keyboard over MIDI;
  later singing and other MIDI instruments. This ADR says where an instrument's code goes and what the rest of the
  app may know about it. It adds no instrument: there is no keyboard code and no MIDI yet.

## Decisions

| Topic | Decision |
|---|---|
| Names | Guitar code is called **Guitar**, bass included (user's decision: precise names for what exists, no invented family name like "fretted"). A keyboard adds `*.Keyboard` next to it. |
| Where it lives | A **namespace and folder per layer**: `Music.Guitar`, `Songs.Guitar`, `Charts.Guitar`, `Analysis.Guitar`, `Synth.Guitar`, `Views.Guitar`, `Ui.Guitar`, `Learn.Guitar`, `App/Screens/Guitar`, `App/Panels/Guitar`. No project per instrument until one needs it; the solution folder `/Instruments/<name>/` is kept for that. |
| An instrument is data | `Music.Instrument` has an id (kept in settings and caches) and a kind (`InstrumentKind`). Guitar and bass are two instruments of the kind `Guitar`. Code that differs between kinds asks the kind; code that differs between guitar and bass compares instruments, inside the guitar's own code. |
| The seam is pitch | What every part can say is its notes as pitches in time (`Part.PitchNotes()` → `PartNote`, `Part.PitchChords()` → `PartChord`). Whatever only hears a part works on that: attack groups and holds, the detection plan, keys, chord names, numerals, scales, rhythm, the aligner. |
| Common type + the guitar's | The same shape in every layer: `Part` / `GuitarPart`, `Chart` / `GuitarChart`, `ChartTheory` / `GuitarTheory`, `LessonContext` / `GuitarContext`, `ChartBuilder` / `GuitarChartBuilder`, `ViewSettings` / `GuitarViewSettings`, `IChartView` / `HighwayView` + `TabView`. The common type holds only what something without strings also has. |
| Judging | `INoteJudge` is the one thing between playing a song and an instrument: it is told what the chart expects and when, and returns verdicts. `AudioNoteJudge` listens (the guitar). An instrument that reports its notes compares them with the same groups. |
| Sound | `PartSynth.Render(Part)` picks the part's voice (`GuitarSynth`). A part without a voice is silence. |
| Gear and seats | A gear is its identity, a connection (`AudioInput` today) and its instrument's setup (`GuitarSetup`). A seat carries its engine input instead of being one, so a gear without an audio input can sit down later. |
| One table per layer that decides | Each layer dispatches on the kind once, for its own concern: `ChartFactory` (Charts), `PartSynth` (Synth), `Instruments` / `InstrumentSupport` (AppCore: new gear, which parts a gear plays, tune-up, the judge, the lesson context), `InstrumentUi` (App: views of a part, the Gear screen's section, the setup's step). Code outside these asks them instead of testing for a bass. |
| Lessons | A lesson says which kind it is written for (`Lesson.For`; null: any). Lesson progress is kept per kind. |
| Hands | Fingering, hand motion and picking stay concrete in `Charts.Guitar.Hands`. There is no abstract hand: one example isn't enough to design one. |

## What a new kind of instrument brings

1. `InstrumentKind` member and its `Instrument`s (Music).
2. A `Part` with its own notes that hands out `PitchNotes()` (Songs), and importers that produce it.
3. A `Chart` subclass if playing it needs more than the pitch view, and its line in `ChartFactory` (Charts).
4. A voice in `PartSynth` (Synth).
5. An `INoteJudge` (Play) and an `InstrumentSupport` (AppCore).
6. Views (`IChartView`), a gear section and a setup step in `InstrumentUi` (App).
7. A `LessonContext` with its `ChartBuilder`, and its own lessons (Learn).

`tests/Shared` holds the smallest such instrument (`TonePart`: pitches only; `ScriptedJudge`: told what was played).
`AnyInstrumentTests` in Play.Tests and Learn.Tests run it through chart, theory, wait mode, judging in time, retiming
and the lessons written for any instrument, so a guitar assumption that creeps back into the common code fails a test.

## Consequences

- The common types are deliberately small. Anything a second instrument turns out to share (a hand, a fingering,
  articulations beyond `NoteTraits`) is lifted when the second instrument is written, not guessed now.
- Not everything is behind a seam yet; [cleanup-4.md](../../work/milestones/cleanup-4.md) lists what still assumes a guitar.
- A keyboard needs engine work this ADR doesn't cover (MIDI input, note events to plugins, a sound source ahead of a
  chain): PLAN §9b.
- 2026-12-01: the keyboard's first round used these seams as they were ([keyboard.md](../keyboard.md)); the sound
  source ahead of a chain is [ADR 0023](0023-note-sources.md). Added to the tables: `InstrumentSupport.ListenedTo`
  and `AddSongs`, `InstrumentUi.ViewsFor`. Lifted out of the guitar's views when the second view was written:
  `NoteLook`, `ViewColors`, `ViewTexts`, `ChartHud`, `LaneCamera`.
