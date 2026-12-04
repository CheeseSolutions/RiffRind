# Cleanup 5: review after the hands, the fingering and the keyboard

Branch `cleanup-5` (2026-12-03), asked for by the user: a global review of everything since cleanup 4 (base `7454e12`;
204 source files changed, about 16,900 lines added). **This page is the review and the proposed packages. Nothing is
changed yet**; the packages are filled in as they are done.

How it was made: eight reviewers each read one area whole (guitar hand planning; drawing, Body and Render; the keyboard
across all layers; AppCore and Play; App and Ui; the audio side; songs, theory, formats, synth, analysis and Learn;
tools, tests, build and docs). Nothing was built or run. The findings listed under "Bugs" and the duplicated-rule
counts in "Themes" were then checked against the code by the lead; the rest is as the reviewers reported it, with
file and line.

## 1. Does it hold up?

**The structure between projects holds.**
- The project graph generated from the project files matches ADR 0011's map: no forbidden edge, no unused reference,
  every project in the solution, every package version used.
- `Fretbuzz.Body` has no references and no instrument words.
- The keyboard went in through the seams cleanup 4 made: `INoteJudge` (play, practice and wait mode run unchanged),
  `Part.PitchNotes`, `IChartView`, the `InstrumentSupport` and `InstrumentUi` tables, the device seam
  (`INoteDevice` → `NoteInput` → engine and `KeyState`). `PcKeyboard` is the only class that maps computer keys.
- The audio thread's steady state is clean in the engine, the effects, `KeysVoice` and all four backends' callbacks.
- No per-frame allocation was found in the views.
- The planners' named cost files, `HandTiming.Move`, `HandReach`/`StringForces`/`HandStrength` in millimetres and
  newtons, `FrettingFit`/`KeyFit` as residuals, `PalmPath` as a function of the song's time, `EffectCatalog`, the
  note curves on `GuitarNote`, `Notes.Frequency`, chord spelling: each still has one home.

**The problems are inside the layers again, and in what a second instrument exposes.** In order of what they will keep
costing:

1. **The guitar's views decide again.** Where each fretting fingertip stands and what every string does are worked out
   in `HighwayView`; the keyboard, built later, gets fingertip millimetres from its plan. The rule "a fingertip is never
   off its fret" is enforced and counted only inside a renderer.
2. **The hold model took ten rounds of tweaks.** When a finger lets go is decided in three stages with competing
   rules; `FingerHold` is 22 positional fields with floats used as kinds; the fretting hand's layout in the view is 310
   lines of ordered passes over shared fields.
3. **"Which instrument" has two answers** (the part's kind, the seat's kind) and each site picks one. `PlayedBy` is a
   bag of `Guitar*` fields that is unpacked and repacked on its way, and two of three ways to open a song drop it.
4. **Rules written once in cleanup 3 have copies again**: struck together (5 definitions), ties (6 derivations), fret
   positions (3 formulas), a millimetre on the highway (2 conversions), travel time (3 models), strings bent together
   (5 predicates), and more in §3.
5. **Words.** About 145 places glue word fragments into a sentence; 15 use a whole-sentence template. `ChartTheory`
   hands out display strings that Learn's index parses back.
6. **Screens decide** (a dozen rules), and a song being played is orchestrated three times.
7. **The engine grew by accretion** from ABI 9 to 12: four near-identical ways to publish memory to the kernel, and
   `EngineCore` keeps per-input state in twelve parallel arrays.
8. **The proof is not in the repo.** The capture and compare scripts live in `~/.cache`, the "must stay 0" counts live
   in a windowed tool with inline thresholds, no test reads them, and the tools have no command-line parser.

## 2. Bugs found on the way

Fix these whatever is decided about the packages. "Read" means found by reading; none was reproduced by running.

**Audio (the non-negotiables)**
- **A plugin fault builds a string on the audio thread**: `Clap.cs:484`, `Vst3.cs:1037`, `Plugins/PluginInstance.cs:158-161`
  (catch-all plus interpolation). Store a fault code, word it on the control thread.
- **The engine's runtime allocates on every UI frame**: `EngineSession.cs:100` polls `GetStatus`;
  `PipeWireBackend.cs:221-229` runs `DesiredLinks`, `ToList`, `ToHashSet` and closures each time. ADR 0001 wants that
  runtime to effectively never collect.
- **An ASIO driver reset drops generated inputs** (a keyboard seat): `AsioBackend.cs:246-250` restarts and calls
  `OnStart` again, but `EngineCore.OnStart` consumed `_pendingInputs` the first time (`EngineCore.cs:132-136`).
  Unverified on Windows, like the rest of ASIO.
- **A C# plugin object can run on two threads when its mode flips**, and `PluginInstance.Run` takes `_pending` with a
  read and then a second exchange (`:132-135`), which can lose an object. **Hot reload** keeps parameter arrays sized
  for the old version (`PluginInstance.cs:15-16, 82-88`).
- The native parameter queue drops silently when full (`NativePlugin.cs:95-96, 116`); teardown timeouts free memory
  that may still be in use (`PluginHost.cs:211-216`, `EngineCore.cs:297-303`).
- `Sdk/Effect.cs:52` calls the author's virtual `Info` on the processing thread at every knob move.

**Songs and import**
- **Guitar Pro ties**: `AlphaTabImporter.cs:219` still sets `LinkNext` on every tie origin; `:151` clears it only when
  the destination is found. The flag survives exactly in the case the comment at `:148` calls wrong.
- **Guitar Pro capo, likely**: the part's `Capo` is set and frets are taken as written (`:120`, `:221`), while
  `GuitarPart.Capo` says frets are absolute. If alphaTab's frets are relative to the capo, such parts sound and are
  judged a capo flat. No test has a capo; needs one file to confirm.

**Play**
- **A lesson's Try is planned for nobody**: `LessonRun.cs:201` opens the session without the player, Watch (`:48`)
  plans with the player's hand and gear. Fingering can differ between the two steps of one exercise. The same on
  resume after a count-in (`SongSession.cs:226-233`).
- **The default part** is ruled twice: `SongSession.DefaultTrack` skips alternate parts, `GuitarSupport.DefaultPart`
  doesn't.
- A keyboard gear whose device is "not set" becomes a captured audio input while still judged by keys (`Gear.ReportsNotes`
  by data vs `ListenedTo` by kind).

**Seen**
- **Pedal colours**: `Pedalboard.cs:207-224` lists the 14 M4 types; all 12 Effects 2 pedals are the default grey.
- **Level meters** fall by a factor per frame (0.9 in one place, 0.92 in three), so they depend on the frame rate.
- On a neck whose nut gap is not 7 mm (Modern, Classical, custom) **the hand and the neck are drawn at two scales**:
  `HandScale = StringGap / 7f` (`HighwayView.Hands.cs:32`) vs `UnitsPerMm = nutGap / NutGapMm` (`NeckShape.cs:115`).
- A still taken right after a seek has no pluck push (`_pluckAlong` is a frame late, `Ringing.cs:52`).

**Tools**
- **`tools/Fretbuzz.Shots` creates a folder from a flag's value**: `Program.cs:33` takes the first argument that is
  not a known flag's value as the output folder and creates it (`:38`); `--from`, `--to`, `--flicks`, `--floor`,
  `--steps` are not in the list. That made 30 empty folders in the repository root (`41.2`, `16`, `planned`, ...);
  they are removed.
- `Takes --synth`, `--keys` and the keys sample open songs unretimed (`formats.Import(...)[0]`), unlike every other
  mode: the bug class fixed for takes on 2026-11-22.
- `KeyStills.cs:125-126` shoots "piano" and "piano-wide" with identical arguments.

## 3. Themes, with the evidence

### 3.1 One source of truth

| Rule | Copies |
|---|---|
| Struck together | `Chart.Together` 0.002 with `<` and with `<=`; `1e-4` in `ChartTheory.cs:160`, `SongKeys.cs:47`, `GuitarSynth` strum; exact `==` in `KeyboardPart`, `Rb3Importer`; `Math.Round(t, 3)` in `SongFacts.cs:96` |
| Ties | `GuitarPart.PitchNotes` (the model's), re-derived in `GuitarSynth.cs:88`, `HighwayView.Ringing.cs:113`, `Plucking.cs:152`, `FingeringPlanner.Path.cs:200`, `FingeringReport.cs:119` |
| Fret wire from the nut | `HandReach.Wire` (Music), `FretScale` (Views), `FretboardLayout.FretX` (Ui) |
| A millimetre on the highway | `HandScale`, `NeckGeometry.UnitsPerMm` |
| Fingertip width | `HandReach.FingertipWidth` 10.5 mm, the view's `AtTip * Broader * 2` |
| String spacing | planner `StringGap` 10.5, the gear's neck, the view |
| Travel time | `GuitarHandTiming.Travel` (per fret, whatever its width), planner `FingerSpeed` in mm, `KeyHandMotion.cs:102` (the same formula in mm) |
| The finger-per-fret frame | `HandReach.FrameFinger` plus fret arithmetic in `HandMotion.cs:242`, `HandIntent.Moves.cs:125`, `HandIntent.Grips.cs:33`, `FingeringPlanner.Shapes.cs:158` |
| Strings bent together | 5 predicates (`Shapes.cs:24`, `:233`, `Phrases.cs:80`, `HandLoad.cs:35`, `HandIntent.Bends.cs:37`) |
| A note without a length | guitar: 35 % of the gap, in motion; keyboard: the same plus a 0.6 s cap, in the holds |
| Reach and barre | `FretHand.Reach`/`Fits` in frets (the chord book only) vs `HandReach.Fits` in mm (the planner): lesson chords and song chords are fingered by different rules |
| Legato on keys | planner `Bound` 0.08, lint `Bound` 0.12 |
| The palm's catch-up | guitar 9 steps, relative threshold; keyboard 7 steps, 2 mm absolute; the keyboard's comment says "the guitar's" |
| Fit weights | six constants declared in both `FrettingFit` and `KeyFit`; two more differ without a stated reason |
| Hann window | 5 copies, two definitions (`/N`, `/(N-1)`) |
| Attack window "46 ms or 10 periods" | `NoteVerifier` (named), `HoldWindow` and `OpenStringDetector.cs:64` (literals) |
| ±50 cents bounds | 6 times in `HarmonicSpectrum`, plus `PluckAnalyzer`, `PitchDetector` |
| dB to gain | `Sdk/Helpers.cs:47`, `SampleMath.cs:22`, `Effect.cs:283`, inline in `Dynamics.cs:120` |
| Polyphase sinc read | `DriftCompensator.cs:194`, `StereoResampler.cs:78` |
| SPSC ring / seqlock | 3 rings, 3 seqlocks |
| MIDI's 128 keys | defined in Play, redeclared, and literal in four more places |
| A tap on a seat | 8 hand-rolled, each handling a stopping engine differently |
| Read JSON / write atomically | 4 stores, 2 debounced savers, one hand-written JSON |
| Input level meter | 5 copies |
| Chord assembly in importers | AlphaTab, Rb3, `GuitarChartBuilder`, `DemoChart` |
| Pedal marks to spans | `MidiImporter`, `AlphaTabImporter.Keyboard` |
| `Scale` | `PartScale` duplicates it; `T5.cs:19` retypes the blues scale; scale lists passed as `int[]` |
| Section lookup | 3 with different tolerance and fallback |
| Hand jump / crossing checks | twice inside Takes (`--check`, `--motion`) |
| `lesson:<id>` argument | Takes, Shots, Dump |

### 3.2 Layers

**Views decide** (ADR 0011: they only draw).
- `HighwayView.Hands.Lay` (`:236-435`): the place of each fingertip in its fret, crowding (`MakesRoom`, `Say`), order,
  the wire clamp, the free fingers' home, the hover string. Unnamed numbers throughout.
- `StringPulls` (`Neck.cs:242-302`), `StringPlucks` and `RingEnvelope` (`Ringing.cs`): what a string does. These are
  chart facts the synth and the hands also need.
- Thumb place by grip, when a plucking finger holds its string, a hands-off press envelope beside the plan's.
- `ChartHud` and `ViewTexts` glue 15 fragments ("next:", "in", "s", "of").

**Screens decide.** The song list's search and sort; unassigned song tones (twice); the play flow in `PlayScreen`
(practice, speed, wait-mode resume, end of song, seek); "seek to the stretch's start" (three times); the seat rule
(`Assign` vs `SetGuest`); a gear's tone (three times); song folders; device lists with "(missing)" (three times); guitar
navigation run by the window (`AppWindow.cs:144-178`); theory assembled in `ReferenceScreen.cs:129-203`; value ranges as
literals.

**AppCore.** `SettingsStore` is persistence, a who-plays state machine, device presence and guitar tuning in one class;
`SetGear` is 35 lines of swap cases and `Reseat` 80 lines of ordered passes. `AppHost` holds about 90 lines of play
flow. `Seat.Input` always equals `Seat.Index`. A few English words are made below the screens (`Gear.DefaultName`,
"Player N", plugin host errors).

**Strings instead of structure.** `ChartTheory` exposes chord names, numerals and progressions as strings
(`SongFacts.cs:120` runs `ChordSymbol.Parse` on them); the key lint returns a dictionary keyed by English sentences;
song-tone choices are `""`, `"<chart>"` or a name; `SongInfo.Format` and the offset's "guitar"/"keyboard" are free
strings; effect ids are literals outside the catalog.

### 3.3 Instruments

- **Played on.** Views, judge and `PlayedBy` follow the seat's gear; chart, synth and lesson chart follow the part. A
  keyboard seat on a guitar part gets a `GuitarChart` that plans fingering, plucking and motion nobody draws, and its
  audition is the guitar synth while live playing is `KeysVoice`.
- **The plan beside the chart** in two schemes: `GuitarChart` owns its hands eagerly, `KeyHands.Of(chart)` is a lazy
  side table; keyboard data is zipped back onto `Chart.Sounds` by index in three places.
- **Common types that name the guitar**: `PlayedBy`, `ViewTexts`, `INoteJudge`'s take methods (the key judge stubs
  them), `Gui.GuitarStrings`/`Theme.Strings`, `ViewOptions` (the twin is `KeyboardViewOptions`), Learn's `Model.cs`
  and `Reference`, `SongFacts` (guitar only, keyboards get no facts).
- **Common screens that name the guitar**: `PlayScreen.cs:216` (V does nothing for a keyboard), `ProfilesScreen`,
  `LessonScreen`, `ReferenceScreen`, `SongSyncScreen` (a keyboard song can't be synced), `SongDetailsScreen`.
- **Twins**: `LookScreen`/`KeyboardLookScreen`, `DemoChart`/`KeyboardDemo`, the two HUDs, the palm cache and probe
  packing, the lint (`enum Oddity` vs strings), report and score.
- **Names**: `Key*` (about keys) and `Keyboard*` (the instrument) are a fine pair; the outliers are `KeysVoice`,
  `KeysInput`, `KeysFigure`, `PartRole.Keys`. One pipe is called note device, note input, note sink, note feed, note
  source and note ring. `Gear.Keys` is a connection, `NoteInput.Keys` a state. "Track" survives the rename in members
  and locals (`GuitarChart.Track`, `DefaultTrack`, `ToTrack`).
- `Gear.Keyboard` (size) is set on the Gear screen and read only by the setup's picture.

### 3.4 Hairy internals

| Where | What |
|---|---|
| `HighwayView.Hands.cs` (1474 lines) | `NeckHand` 310 lines of ordered passes; inputs half parameters, half fields `Lay` left behind; `Lay` runs per palm moment and must run last for the frame to restore them |
| `HandIntent` / `FingerHold` | 22 positional fields; `Wire`, `Light`, `Pick` are floats compared with 0; `double.MinValue` as "none"; `Early` overloaded by sign and written by three passes; `Min(End, Cut)` 12 times |
| Release of a finger | planner `HeldUntil` → intent `End`/`Cut`/`Leave` → `HandMotion.Finger` recomputes it every frame (`:346-372`), against both types' stated contract |
| `Fingering` | built through internal setters; `HandIntent.Of` writes back into `Fingering` and `HandLoad` |
| `Planning.Move` | 148 lines of sibling exceptions on the same facts (`Path.cs:138-285`) |
| `HandMotion.Finger`, `CollectHolds` | six early-returning pose builders, four clocks; four merge rules with copied arithmetic |
| The picking hand | its visit to the neck lives in the fretting hand's motion; `Plucking` is plan and motion in one class |
| `KeyHandMotion` constructor | five passes inline in 90 lines; `Rings()` applied twice by different conditions |
| `PlayDetection` | timed and following modes interleaved; the group "was played" decided in the judge and again in `Followed`, with two cursors |
| `EngineCore` | static, 611 lines, `Process` 183 lines, twelve parallel per-input arrays |
| `Vst3.cs` (1259), `Clap.cs` (798) | shared hosting logic written in both |
| `Takes/Program.cs` (1105) | an if-chain of about 20 modes; the option helper defined seven times |
| `Shots/HandCheck.Run` | 215 lines, 60 locals, every threshold inline |
| `BoxBatch.Add`, `BodyBatch.Draw` | five shear parameters by two naming schemes; 14 parameters |
| `Thresholds` presets | eight positional doubles |

Loose numbers are back mainly in `HandMotion.cs`, `Plucking.Motion.cs`, `HighwayView.Hands.cs`, `PlayDetection.cs`,
`DetectionPlan.Build`, `LessonRun`/`LessonSession` and `ChordFingerings`.

### 3.5 Words

- `T(key, args)` 15 times; `T(...)` inside an interpolated string about 145 times (`SetupScreen` 13, `SongSyncScreen`
  12, `Pedalboard` 12, `SongDetailsScreen` 10). Keys are word stubs (`songs.count = "songs"`).
- Three placeholder mechanisms (`T(key, args)`, `string.Format`, `.Replace("{c}", ...)`).
- English outside the table: key names in `Gui.Widgets.cs:476`, `PlayScreen.cs:86`, `Pedalboard.cs:24`, `FileManager.cs:22`.
- `Texts.cs`: 5 dead keys of 723; ordered by date, not by screen (`songs.*` in six runs); 79 keys are reached only
  through built names, which nothing guards.

### 3.6 Proof, tools, tests, docs

- The harness code-quality §8 relies on is four per-branch script copies in `~/.cache/fretbuzz`. `Takes --dump` covers
  guitar parts only: there is no byte-identical proof for the keyboard's plan.
- "Off-fret must stay 0" and every count quoted in the status notes are defined in `tools/Fretbuzz.Shots/HandCheck.cs`.
  No test reads `IHandProbe`, `FingeringLint` or `KeyFingeringReport`. `Views.Tests` has nothing on hands.
- Tools build charts with `new GuitarChart(...)` 13 times beside `ChartFactory.Make`: a new `PlayedBy` field reaches
  the game but not the measurement. `Takes --wait` re-implements the game's wait loop.
- An unknown tool flag is silently ignored. The same hand-size option is `--reach` for the guitar and `--hand` for keys.
- The flaky allocation tests already count per thread; the weak part is the warm-up (first calls of some overloads
  fall inside the measured window). The idiom is copied 15 times. The flaky Guitar Pro test: four test classes drive
  alphaTab at once; **if alphaTab isn't thread-safe the app has the same exposure** (library scan and Learn index in
  the background while a song opens).
- The same guitar-chart fixture is written in seven test files; `[40, 45, 50, 55, 59, 64]` about 45 times.
- Docs: `code-quality.md` §1 names `Game.Hands.RealNeck`, `ChartData.Together`, `Note.BendAt`; §7's example (the
  classic fret rule as an option) contradicts Fingering 2. `PLAN.md` §9b still has the keyboard on branches.
  `ghost-hands.md` reads `HandRig` and `Habits` as current. `keyboard.md`'s "Open" lists things that are built.
  ADR 0011 `:86` points at `SongsPanel.Formats`. `M9-detection.md` gives a command for the retired Technique Tour.
- `CLAUDE.md`'s status is 74 KB loaded into every session; it says "history" 12 times and "unmerged" 4 times for
  branches that later lines call merged.
- Leftovers: `imgui.ini` tracked in the root; the `"tone"` start-screen alias; 19 folders in `src`, `tests` and `tools`
  that hold only `bin`/`obj` of renamed projects (untracked); `KeysFingering.Pig`, which never read a real file;
  `Technique.HighDensity` and three `ChordStyle` flags written and never read; about a dozen members nobody reads
  (`Gear.Auto`, `SettingsStore.NeckOf`/`Guests`/`CanAddPlayer`, `PlayDetection._followStart`, ...).

## 4. Proposed packages

One commit each, proven as in code-quality §8. Order matters: the proof first, then the models other packages build
on. "Same output" means dump, fingering listings, effect hashes and stills unchanged.

| # | Package | Contents | Proof / visible |
|---|---|---|---|
| 0 | **Bugs and leftovers** | Everything in §2; dead members and flags; `imgui.ini`; stale folders | Listed one by one as visible changes |
| 1 | **The proof in the repo** | `scripts/prove.sh capture/compare`; keyboard hands in `--dump`; hand measures out of `HandCheck` into a library with named thresholds; tests for off-fret = 0 and the lints on demo and lesson charts; one command line for the tools (unknown flag is an error); tools build charts through `ChartFactory`; shared test fixtures and an allocation assert | Tools' output unchanged |
| 2 | **One note model** | `Together` and a struck-together iterator in Songs; `TiedFrom` read by synth, views and plans; `ChordNote` computed; staccato end; `Part.Scale` is a `Scale`; `PedalSpan.FromMarks`; a `GuitarPartBuilder` for importers; "track" names | Same output |
| 3 | **Played on, and a song opened one way** | The seat's kind decided once in AppCore and handed to chart, synth and views; `PlayedBy { Hand, Guitar }` passed whole; `SongSession.Open` with required part choices; `PlayRun` in AppCore used by `PlayScreen` and `LessonRun`; follow verdicts per attack; `ITakeSource` | Lesson tries follow the player; auditions follow the seat |
| 4 | **Who plays, seats, storage** | `Roster` out of `SettingsStore`, one `SetProfile`; a gear's connection from its kind; `Seat.Input` gone or used everywhere; `EngineSession.OpenSeatTap` and scoped level overrides; `JsonFile` and a save timer; a `PartKey` and one per-song-part map; enums for sentinel strings | `machine.json` changes shape (not migrated) |
| 5 | **The neck in millimetres, once** | `NeckShape`, presets and the heel to `Music.Guitar`; one fret formula; one `UnitsPerMm` for neck and hand; one fingertip width and string gap; `HandReach.FrameFret`; `HandTiming.Travel(mm)` for both instruments | Hand size on non-7 mm necks changes; motion timing may shift slightly: measured |
| 6 | **The guitar's hold model** | `HoldKind`, `Shift`/`Glide` sub-records, one release pass in the intent (motion only interpolates), the unwritten-length rule shared with the keyboard; immutable `Fingering`/`HandLoad`/`HandIntent`; bend groups; `Planning.Move` and `HandMotion.Finger` as passes; `Plucking` split from its motion, visits moved to it; the chord book on `HandReach` | Same output where rules don't merge; each merged rule listed and measured (`--score`, `--lint`, `Shots --check`, flick films) |
| 7 | **Views only draw the guitar's hands** | String states (bend, pull, pluck push) and finger places (mm) planned in Charts; off-fret becomes a Charts test; `HighwayView.Hands` split into layout, fretting, picking and labels with a `LaidHand` value; the picking hand laid out before the strings | Stills identical except the first frame after a seek |
| 8 | **Keyboard plan and shared hand machinery** | `KeyMoments` built once; `KeyHandMotion` as passes; written data per sound on the chart; `KeyOddity` lint; `PalmCache`, one catch-up, shared fit terms and probe state in `Views/Body`; shared demo scenes and a Look page frame; `ChartHud.Draw`; names (`Keys*` outliers, the note pipe) | Keys stills and listings identical; the catch-up rule needs a choice |
| 9 | **Theory as structure, words as sentences** | `ChartTheory` hands out symbols, keys and progression records; Learn's index reads them; spelling helpers in Music used by Reference; `ViewTexts` as templates; every glued sentence a `{placeholder}` template; one placeholder mechanism; `Texts` per screen; a test that built keys exist | Wording may change slightly where fragments become sentences |
| 10 | **Screens draw** | The decisions of §3.2 into AppCore; `InstrumentUi` extended so common screens name no instrument; `Gui` master/detail, `LevelMeter`, standard hints, widget ids; start options in one table; pedal colours by category; a `HardwareLook` on `Theme` | Screenshots identical except pedals and meters |
| 11 | **The engine's shape** (ABI 13) | `InputStrip`; one published-slot mechanism; feeds and notes as one "input source"; a lasting input mapping; ring header and seqlock once; `BlockInstances<T>` for both plugin hosts; shared CLAP/VST3 base; a backend stream helper | Effect hashes identical; muted probe on the cable; Wine smoke test |
| 12 | **Analysis, Dsp, Sdk helpers** | Hann and peak pass once; `HarmonicSpectrum.Window`; `Notes.Ratio(cents)`; one dB formula; `SincTable.Read`; `Thresholds` with named arguments | Detection benchmark and effect hashes identical |
| 13 | **Docs** | `code-quality.md` table and §7/§8; ADR 0011 amendment; `PLAN.md`; "superseded" lines in `ghost-hands.md`; `keyboard.md`; the status log moved out of `CLAUDE.md` if the user wants it | none |

Packages 6 and 7 are the large ones and the ones that touch what the user has checked by eye most (Hurricane's hands).
Package 7 is also the step ADR 0020 and `docs/fingering.md` §17 left open ("the plan asking the view's fit" needs the
neck below Views, which package 5 does).

## 5. For the user to decide

1. **Scope**: all fourteen, or stop after a subset (0–5 are the foundations; 6–8 the hands; 9–10 the app; 11–12 audio).
2. **The palm's catch-up**: the guitar's rule or the keyboard's becomes the shared one (package 8).
3. **The 0.6 s cap on a note without a length**: asked for on the keyboard; the guitar never got it (package 6).
4. **`Gear.Keyboard` (size)**: wire it into the play view or drop it until a MIDI device exists.
5. **`Takes --keys --pig`**: remove, or keep marked as never run.
6. **`CLAUDE.md`**: move the history to `docs/history.md` and keep rules, current names, the "after a change run" table
   and the open list.
7. **Whether alphaTab may be called from two threads**: decides between a lock in the importer and a test collection.

## 6. Done so far

### Package 0: bugs and leftovers (2026-12-04)

Proven with `scripts/prove.sh` (new, see package 1): dump, fingering listings, theory, synth WAV, effect hashes, keys
listings and all 541 stills are the same as before. All tests pass. **Nothing was heard or played; no plugin, ASIO
device or capo'd file other than the test's was tried.**

Fixed:
- **Plugin faults make no words on the audio thread.** Native plugins store a flag and the format's status
  (`NativePlugin.FailProcessing`), C# plugins the exception; `Fault` words them when a screen asks.
- **A C# plugin object runs on one thread at a time** (`PluginInstance.Run` takes a flag; the one that comes second
  passes its input through), a pending object is taken in one step, and a reloaded plugin with more or fewer parameters
  no longer gets `NaN` or an index out of range (new parameters keep their defaults; remapping by id is package 11).
- **The SDK asks an effect for its `Info` once**, not on the processing thread at every knob move.
- **PipeWire's status is read from fields** that `Reconcile` fills; polling it every frame allocates nothing.
- **A backend that restarts itself keeps the engine's inputs** (`EngineCore` keeps the mapping until the engine stops;
  tested without a device).
- **Guitar Pro capo**: confirmed by a new test (alphaTab counts frets from the capo; a part with a capo at 2 was
  imported two semitones flat). Frets, slide targets and chord shapes are now counted from the nut.
  **Visible and audible: Guitar Pro songs with a capo are drawn two (or however many) frets up and judged at the
  pitch they sound.**
- **Guitar Pro ties**: a tie origin no longer carries `LinkNext` at all.
- **A lesson's Try** is planned for the seat's player like its Watch, and a song reopened after a count-in keeps its
  players' charts.
- **Pedals of Effects 2 have colours**; an effect without one takes its category's instead of the grey of a missing one.
  **Visible, not looked at.**
- **Level meters fall by time** (`Gui.LevelMeter`/`HoldLevel`, 0.2 s), the same at any frame rate; four copies gone.
- `tools/Fretbuzz.Shots` takes its folder only as the first argument; `Takes --keys`, `--synth` and the keys sample
  open songs as the game plays them; the duplicate "piano-wide" still and a no-op filter in `Through.cs` are gone.
- The two flaky allocation tests use `tests/Shared/Allocations.AssertNone` (up to three rounds: what allocates as it
  runs does so every time; reports the bytes).
- Removed: `imgui.ini`, the `tone` start-screen alias, five dead text keys, `PlayDetection._followStart`, the 30 empty
  folders in the root. A stale ABI message ("1..4 inputs") and a doubled summary are corrected.

Left for their packages (they change behaviour that wants measuring, or need the redesign):
- the hand and the neck at two millimetre scales (package 5), the pluck push after a seek (7);
- the default part's two rules (3), a keyboard gear without a device (4);
- the native parameter queue and the teardown timeouts (11);
- dead model flags (`Technique.HighDensity`, three `ChordStyle` flags): they change the dump, so package 2;
- members only tests read (`Gear.Auto`, `SettingsStore.NeckOf`/`Guests`/`CanAddPlayer`, `ToneService.HasSongTone`,
  `SongTones.PlayingChart`) stay: the review counted them as dead, they are the tests' way to see state.

### Package 1: the proof in the repository (2026-12-04)

- `scripts/prove.sh capture <name>` / `compare <name> [against]` with `tools/prove-songs.txt`: dump, fingering and keys
  listings, theory, a synth WAV, effect hashes, the drawn hands' checks (guitar and keys) and every still;
  `QUICK=1` leaves the pictures and hand checks out. The baseline is `before`.
- The stills tool and Takes build charts the game's way: `ChartFactory.Make(song, GuitarPart, PlayedBy)` returns a
  `GuitarChart`; no tool or screen calls `new GuitarChart` any more.
- `tests/Fretbuzz.Charts.Tests/Fixtures.cs`: the plain chart two test classes built alike.
- `tools/Shared/CommandLine.cs`: Takes and Sync declare their options per mode (`tools/Fretbuzz.Takes/Modes/`,
  `Mode.cs`, `SongArgument`, `SampleList`, `Take.Files`). 67 of 70 captured invocations print the same bytes; the
  three that differ are two crashes' stack traces and Sync's fuller usage. **Changed on purpose:** an unknown
  option, a missing value or a non-number is an error (exit 2) instead of being ignored; `--help`; an option's value
  is no longer mistaken for the takes folder; a song mode given a missing file throws instead of "No takes in".
- Found on the way and fixed: `MusicalKey.ToString()` recursed without end through `Relative` (`Takes --index` with
  a count of 10 or less crashed on `main` too); it prints the key's name, with a test.

Not run: `--compare --through` (needs models and IRs), `--keys --pig` on real data.

### Package 2, first part: one note model (2026-12-04)

Output identical to `before` (text, hand checks, 552 stills); all tests pass.

- Struck together: `Part.Together` / `Part.StruckTogether` at every grouping site (theory, keys, detection plan,
  rhythm, the guitar chart, the keyboard part, the synth's strum). Three sites had `1e-4` or `==`; no captured
  output moved.
- Ties: `GuitarPart.TiedFrom(notes)`; the synth, the plucking plan and the ringing strings read it.
- `GuitarNote.StaccatoEnd`, `PartScale(Root, Scale)` (a `Music.Scale`, not a copy of its fields),
  `PedalSpan.FromMarks` (MIDI and MusicXML/Guitar Pro pedals).
- Names: `GuitarChart.Part` (was `Track`), `SongPart.Part`/`PartIndex`, `SongSession.DefaultPart`, `ToPart`.
- The song index counts single notes by `Chord < 0`, not the duplicate flag.

Still open in package 2: `Technique.ChordNote` itself and the dead flags (the dump changes), a builder for the
importers' chord assembly, `FingeringPlanner.Path`/`FingeringReport`'s own tie tests (they ask slightly different
questions: left until the hold model, package 6), local variables still called `track`.

### Package 12, part (2026-12-04)

`Notes.Ratio(cents)`; `HarmonicSpectrum.PeakAt` is the one peak search (`Salience` had a copy), with `PeakCents`,
`SharedCents`, `WindowPeriods`, `LongestWindowSeconds` named. The detection benchmark's baseline is unchanged.

### Package 2, the rest (2026-12-04)

`Technique.ChordNote` is gone (a chord note is one with `GuitarNote.Chord >= 0`), with `Technique.HighDensity` and
`ChordStyle.Arpeggio`/`LinkNext`/`Ignore`, which nothing read. The dump did not change (it never printed them).
`Takes --keys --pig` is removed (the user's decision).

### Package 3: played on, and a song opened one way (2026-12-04)

Text outputs, hand checks and all 552 stills identical to `before`; all tests pass; the play, practice and songs
screens were opened once each on a copy of the settings. **Nothing was played or heard.**

- `PlayedBy(Hand, Guitar, On)`: the guitar's part of it is one `GuitarPlayedBy`; `GuitarChart` takes the whole value.
- **Played on** is decided once, in `Instruments.PlayedBy(settings, seat, part)` (the seat's gear; the part's own
  instrument where nobody sits). The app and the lessons ask it.
- `PlayRun` (AppCore): detections, practice, waiting, steps, the end of the song, takes on leaving. `PlayScreen`
  draws it; a lesson's try shares its frame (`PlayRun.Follow`).
- `SongSession.Open(entry, song, IReadOnlyList<PartChoice>)`: who plays what is always said; the session's own
  default part is gone. One default-part rule: `InstrumentSupport.DefaultPart(gear, parts)` over `PartSummary.First`.
- `ITakeSource`: only a judge that listens records takes; the key judge's stubs are gone.
- `ViewStills.RingPhase` / `NoteLook.RingPhase`: the waiting ring's phase had two copies and made one still differ
  from run to run; `prove.sh` stops when the build fails.

**Changed on purpose:**
- A guitar part played from a keyboard seat gets a plain chart (the guitar's theory, no fingering, plucking or hand
  motion planned for nobody to see), and its audition (Song tones → Listen) sounds on the keys' voice, as playing it
  live does. Unheard.
- A song's default part skips alternate arrangements for every instrument (the app's rule did not; the session's
  did): an alternate lead listed first is no longer the part a guitar starts on.
- The pause menu offers "record a take" only where the instrument is listened to (for a keyboard it did nothing).

Not done: "follow verdicts per attack" (the note was too thin to act on without a second look at `PlayDetection`).

### Package 4: who plays, seats, storage (2026-12-04)

Text outputs identical to `before` (the pictures don't draw any of this); all tests pass; the main menu, Gear and
Songs screens were opened on a copy of the settings. **Nothing was played; who-plays was exercised by its tests only.**

- `Roster` (`SettingsStore.Roster`): seats, guests, players, adding and removing players, a player's gear, devices
  coming and going. `SettingsStore` keeps the settings, the profiles and their files. Callers say
  `Settings.Roster.Seats` and so on.
- `Roster.SetProfile(player, profile)` is the one way to say whose place it is (the seats panel chose between two).
- `Seat(Index, Gear, Profile)`: a seat's index is its engine input; the field that always equalled it is gone.
- `MachineSettings.SongParts` (by `PartKey`): `SongPartSettings { Tones, Fingerstyle }` with `ToneChoice(Kind, Name)`
  replaces `SongTones` (`""` / `"<chart>"` / a name) and the `Fingerstyle` list. `PartKey.Of` replaces
  `SongTones.Key` (progress and fingerstyle used a key named after tones).
- `AvOffsets.MeasuredBy` is an enum (`OffsetSource`), not a free string.
- `Songs.SafeFile.Write` (six copies of temp file + rename), `SaveTimer` (settings and tones), `TapSpec.Listening`
  (seven copies of the same tap).
- `EngineSession.SilenceInputs(owner, on)` / `MuteOutput(owner, on)`: the tuner and the latency test no longer write
  engine levels themselves and put them back; a restart keeps an override, and two tuners don't unmute each other.
- A gear reports its notes by its kind, not by whether a device was chosen (`Gear.ReportsNotes`): a keyboard gear
  without a device was treated as an audio gear on input "" (test added).

**`machine.json` changes shape, nothing migrated** (the version stays 5, so gears are kept): the choices under
`songTones` and `fingerstyle` of an existing file are dropped at the next save, and `avOffsets[].input`.

### Package 5: the neck in millimetres (2026-12-04)

Dump, listings, hand checks and 551 of 552 stills identical to `before`; all tests pass. **Stills only, not seen in play.**

- `NeckShape`, `NeckProfile`, the presets and the heel (`NeckShape.Heel`, was `Charts.RealNeck`) are in
  `Music.Guitar`: the plan can ask a neck's measures without the view (what package 7 needs). The view keeps
  `NeckGeometry` and `NeckFacing` (`Views/Guitar/NeckGeometry.cs`).
- One millimetre on the highway: the hand is drawn at `NeckGeometry.UnitsPerMm` (it was a second constant that
  assumed 7 mm between strings at the nut).
- `HandReach.StringGap` (the planner and its report each had 10.5), `FretHand.Home(position, finger)` beside
  `Position` (the arithmetic stood in the motion, the moves and the grips).
- The frets: a test (`A_real_necks_frets_are_where_the_fingering_is_planned_for`) holds the view's `FretScale`
  and the plan's `HandReach.Wire` together.

**Changed on purpose:** on a neck whose strings aren't 7 mm apart at the nut (Modern 7.1, Classical 8.6) the ghost
hands are drawn as large as the neck (classical: 23 % larger than before, when the hand was too small for it).
One still shows it (`instruments-11`).

**Not done, and why:**
- `FretScale.Wire` calling `HandReach.Wire`: tried; double instead of float arithmetic moved 233 stills by a few
  pixels and the hand check's counts by one or two. Not worth re-checking the hands by eye; the test guards it.
- `Ui.FretboardLayout.FretX` keeps its formula: Ui references only Render (ADR 0011), and it draws a share of a
  rectangle, not millimetres.
- One travel time in millimetres for both instruments: the guitar's is per fret and string, the keyboard's per
  millimetre. Merging would retime every guitar move the user has checked, and the user's answer on the unwritten
  note length (decision 3: the instruments may differ) applies here as well. Left as two rules.
- The view's fingertip thickness comes from the hand's anatomy and size, the plan's `FingertipWidth` is one figure:
  joining them is package 7's (finger places planned in Charts).

### Package 6: the guitar's hold model, in part (2026-12-04)

Dump, listings, hand checks and all 552 stills identical to package 5's; all tests pass.

- `FingerHold.Until` (`Min(End, Cut)` stood in ten places), `Shifts`, `OnWire`, `Laid`, `Plain`: the comparisons with
  `double.MinValue` and of float flags with 0 have names.
- A finger's release and its way to the next note are worked out once per hold (`HandMotion.Leaving`,
  `LeavingOf`), not in every frame's pose: `HandMotion.Finger` reads them and interpolates.
- The planner's move cost is four passes: the shift, `Led` (what the note before on the string asks), `Travelled`
  (the finger's own way), `Beside` (the other fingers), over a `Step` record. The sums are added in the old order, so
  the plan is bit for bit the same.
- `GuitarNote.BentWith` for two strings bent together at a fret (three of the five predicates were this rule; the
  load's and the bend direction's ask other questions and stay).
- `HandIntent.Of` no longer writes into `Fingering`: the plan's stages (fingers, load, intent, bend directions) are
  listed in `FingeringPlanner.Plan`.

**Not done, and why:**
- The unwritten-length rule shared with the keyboard: the user's decision 3 (the instruments may differ).
- Fully immutable `Fingering`/`HandLoad`: the intent hands the load its helpers while it builds the holds, and the
  grips read the load. Untangling it means the helpers become a result of the intent that the load is then built
  with: a change to the order of the plan's stages, to do with package 7 (finger places planned in Charts), which
  reorders them anyway.
- `HoldKind` and `Shift`/`Glide` sub-records on `FingerHold`: the named predicates cover the readability; the
  sub-records would touch every `with` in the intent's passes for no change in behaviour.
- `Plucking` split from its motion, the picking hand's visits moved to it; `CollectHolds`' merge rules: open.
- The chord book on `HandReach` (lesson chords fingered by the planner's rule in millimetres): it would change
  the chord boxes of the lessons, which the user and a second user have gone through. **For the user to decide.**

### Package 12, the rest (2026-12-04)

Effect hashes and text outputs identical; the detection benchmark's baseline unchanged.

- `Dsp.Spectral.Window.Hann` / `HannSymmetric`: the nine copies (six in `src`, three in Takes) say which of the two
  forms they use; nothing changes form.
- The compressor's gain uses the effects' `DbToGain`.

**Not done, and why:** one dB formula for all of Dsp. `Effect.DbToGain` (`db * 0.05f`, no floor) and
`SampleMath.DbToGain` (`db / 20f`, silent under -90 dB) differ in the last bit and at the floor: merging them changes
effect hashes for no audible reason, and nothing can be heard here to check. The Sdk's `ToGain` is the plugin
contract's own (the Sdk references nothing). `SincTable.Read` for the two polyphase readers and named arguments for
`Thresholds` are open.

### Package 8, in part: shared hand machinery (2026-12-04)

Dump, listings and hand checks identical; stills identical but for the two things below.

- `Views/Body/HandFit`: the six fit weights `FrettingFit` and `KeyFit` both declared (`TurnArm`, `MustReach`,
  `Comfort`, `WristHolds`, `HomeTurn`, `ThumbReach`). What differs per instrument stays with each fit.
- **The stills flake is found and fixed**: the "one button's focus highlight" that differed between runs
  (keyboard hands' notes) was the real mouse pointer resting over the window and lighting up the quiz button under
  it. While pictures are taken (`FRETBUZZ_STILLS`, `FRETBUZZ_SCREENSHOT`) the window ignores the pointer. The
  `before` capture has the highlight in 55 lesson stills (about 1,200 pixels each); captures from here on don't, so
  compare against `after-p8` (`~/.cache/fretbuzz/prove/after-p8`), not `before`.

**Not done:** the palm's catch-up (waits for decision 2; sharing only the search would need a generic callback over
ref locals for eight lines), `KeyMoments`, `KeyHandMotion` as passes, `KeyOddity`, the palm cache and probe state,
shared demo scenes and Look page frame, `ChartHud.Draw`, the `Keys*` names.

### Package 9, in part: the views' words as sentences (2026-12-04)

All 552 stills identical (and identical between two runs: the mouse fix holds); all tests pass.

- `ViewTexts` holds whole templates with named places ("next: {name} in {seconds}s", "{range} · frets {low}–{high}")
  instead of fifteen fragments glued in the HUD; `ViewTexts.Fill` writes one without allocating, `Filled` makes a
  string. The string table's `view.*` keys are the templates; `ShellContext.ViewTexts` builds them once (the two
  view panels each did).

- `ChartTheory.Chords`: the symbol behind every chord name. Learn's index counts chord kinds from it instead of
  parsing the shown name back. `Takes --index` prints a hash of every section's facts, and `scripts/prove.sh` keeps it
  for the first 150 songs (`index.txt`): the same with and without the change.

**Not done:** keys and progressions as records (they are still strings; `Find.cs` still parses the index's stored
chord names, which are its file format); the about 145 `T(...)` inside interpolated strings on the screens; one placeholder mechanism for
`T(key, args)`, `string.Format` and `.Replace`; `Texts` ordered per screen; a test that built keys exist.

### Package 10, in part: screens draw (2026-12-04)

Stills identical; the Gear and Settings screens opened on a copy of the settings.

- `Pickers.Devices`: the dropdown of devices with "Not set" and the chosen one marked missing, built in three places
  (audio in Settings, a gear's input, a keyboard's note device). "{name} (missing)" is one sentence in the table.
- `ShellContext.DefaultToneChoice`: "The default ({name})", glued in three places.

**Not done:** the decisions the review lists under "Screens decide" other than the play flow (package 3) and who
plays (package 4): the song list's search and sort, song folders, guitar navigation run by the window, theory
assembled in `ReferenceScreen`, value ranges as literals; `InstrumentUi` for the common screens that name the
guitar; `Gui` master/detail, `LevelMeter`, standard hints; start options in one table; pedal colours by category.

### Where the branch stands (2026-12-04)

Done: packages 0 to 5, 12 and 13; 6, 8, 9 and 10 in part (each section above lists what is open and why).
Not started: **7** (string states and finger places planned in Charts, `HighwayView.Hands` split) and **11** (the
engine's shape, ABI 13). Both were left on purpose: 7 moves the code the user has checked by eye most and wants the
user's look at Hurricane after it; 11 needs the native engine republished and the muted probe on the cable, so the
cable plugged in. The latest capture to compare against is `~/.cache/fretbuzz/prove/after-p10`.
The user answered decisions 2, 4 and 7 and the lesson chords on 2026-12-04 (the sections below).

### The user's answers to decisions 2, 4 and 7 (2026-12-04: "go with your recommendations")

- **2, the palm's catch-up: every hand has the guitar's rule** (`HandFit.PalmShort`, `CatchUpSteps`): the keyboard's
  palm is brought up only as far as its fingers are short of where the moment's own place would have them, not to an
  absolute 2 mm. Guitar outputs and all 552 stills identical. Keyboard hand check, before → after (left / right hand):
  Für Elise twitches 288 → 136 / 268 → 149, starts and stops 87 → 48 / 61 → 20, jerks 696 → 640 / 402 → 396, joint
  snaps 766 → 741 / 896 → 870, off-key frames 17 → 16 / 0 (not the catch-up's doing: still open); Canon in D
  twitches 109 → 83 / 40 → 15, starts and stops 24 → 15 / 16 → 5; the demo unchanged on the left, 9 → 8 twitches on
  the right. More frames have a finger short of its key before it is put there (Für Elise 1370 → 1464 / 1115 → 1203).
  **Numbers only, not seen in play.**
- **4, `Gear.Keyboard` (size) is gone**, with its dropdown on the Gear screen and `KeyLayout.Sizes`: nothing but the
  setup step's picture read it. That picture now shows the keys there are to press (the computer's rows, as the Gear
  screen does). A MIDI keyboard will bring its own size.
- **7, alphaTab imports one at a time** (`AlphaTabImporter.OneAtATime`): the library scan, the Learn index and a song
  being opened no longer run it side by side. Whether it was the cause of the flaky Guitar Pro test is not proven;
  the test hasn't failed since, in six full runs.

### The chord book on the hand's reach (2026-12-04; the user: "if it makes it more realistic, sure, we can re-review")

`ChordFingerings.For` and `Ways` (and through them `Settle`/`Together`) ask `HandReach` in millimetres, as the
fingering plan of a song does: `FretHand.Reach`/`Fits` (frets, whatever the neck) are gone. A shape is refused when a
pair of its fingers is further apart than that pair stretches on that neck (with `HeldSlack` 1.1: a chord is set and
held), and it costs its span in millimetres (four frets weigh less up the neck), its most stretched pair
(`Stretched`) and a ring and little finger splayed across the strings (`Splayed`). All three weights are estimates.

**Changed on purpose, to re-review:**
- First choices in standard tuning: 86 of 288 chords (12 roots × 24 kinds). The open chords keep theirs (C, D, E, F,
  G, A, Am, Em, Dm, the sevenths, the sus chords of D, A, E). Barre chords take the place of stretched open-position
  grips: Cm x31013 → x35543, C♯m x42120 → x46654, G♯m 421104 → 466444, A♯ x10331 → x13331, G♯ 431114 → 466544,
  D♯ xx1343 → x65343; Cadd9 x30010 → x32030, C9 x30310 → x32330, Cm7 x31313 → x35343, C♯7 x43101 → x43404.
  Questionable: C13 x35355 → 857556, Csus4 x33013 → x33011.
- A bass (864 mm): 71 of 288, and three more chords have no fingering at all (12 instead of 9; all 13ths and add9s).
- Lessons: 11 stills differ (T4.3, T4.8, T6.1, T6.7, T8.2, T8.4, T8.5, E2.2) and the exercises of T4.8, T6.1, T6.7,
  T8.4 and P10.3 play other voicings or fingers. T4.8's "The A shape" now shows the A-shape barre; it drew
  6-5-3-3-3-6 before. All 312 lesson tests pass (quiz answers are checked against the theory, not the shapes).
- Songs: the planner knows more arpeggios as held chords (the book has their shape now). In the proof's songs only
  the Guitar Pro Wanted Dead or Alive's 12-string part changes: 9 arpeggios are held as their chord, no note changes
  finger; its hand check stays 0 out of shape / 0 off-fret. Hurricane is identical. The fingering sample: 83.17 %
  agreement and the lint's counts unchanged.

**Not done:** the profile's hand size and the gear's scale length don't reach the lessons' and the tuner's chord
boxes yet (they are for a medium hand on the instrument's usual neck). **Seen in two stills only.**
Compare against `~/.cache/fretbuzz/prove/after-chords` from here on.

### From the user's first look at the branch (2026-12-04): two songs without a title

Not from the cleanup: two MusicXML files in `Songs/Keyboard` (The Entertainer, Chopin's Waltz in A minor) have no
title in their header, and the list showed them as empty rows. A song whose file gives no title is called after its
file (`ISongFormat.ImportNamed`, the one way a song is imported; `TitleFromFile`), and a part the file doesn't name is
shown as what it is played on ("Keyboard 1", "Keyboard 2"). The library cache is version 3, so **the library scans
once again at the next start**. Open: two unnamed parts of one song share a `PartKey` (their progress and choices).

### Reported by the user (2026-12-04): a one-frame jitter in Hurricane's intro solo at 43.4 s (fixed, see the end of this section)

The little finger takes fret 17 of the high E with the index at 12, 80 ms after the held 12/15 figure ends. Traced
with `Shots --song <Hurricane> --check --from 43.2 --to 43.8 --trace --joints`: the palm is brought up at once for
two frames (caught up 0.23 and 0.35 at 43.400 and 43.417, then 0) and turns 7.9° in the one frame at 43.417, as the
finger's press goes from 0 to 1 in two frames; the moment's own fit first drifts 0.19 toward the nut and then leaps
0.41 the other way. Not from the cleanup: the hand check's output is identical to the capture taken before it. For
package 7 (the palm's path doesn't see the little finger's claim coming; the hand's position goes 12 → 13 → 12
within 0.2 s for the reach).

More on it (same day), nothing changed in the code:
- The plan has the hand at 12, at 13 for 0.16 s (43.434 to 43.598, the little finger's one note), and at 12 again,
  with the index down on fret 12 and the ring on 15 all the while: a pivot, planned as two shifts. The first has
  50 ms (the held 12/15 figure ends at 43.373).
- The moment's own fit turns the hand 33° (27° to −6°) between 43.35 and 43.48, 12° of it in one frame; the planned
  path spreads that to 6° a frame at most. On the path the index is 2.2 to 2.4 mm short at 43.400 and 43.417 (1.7
  allowed), so the palm is brought up 23 % and 35 % toward a fit that is heading the other way along the neck: the
  palm stands still for a frame and then moves 3 mm in the next (the jitter), and turns 4.3°, 7.9°, 3.7°.
- Tried and dropped, both measured on Hurricane's lead with `--check`: (1) the path tightening on the palm's turn as
  well as its place: no catch-up at 43.4, but the path follows the fit's leap (9.2° in a frame) and the twitches go
  40 → 56; (2) free fingers going ahead to the next position 0.15 s early: this moment unchanged, twitches 40 → 43,
  joint snaps 93 → 102.
- What is left to look at: why the planner prefers the hop to a stretch from 12 (the lint counts 122 such
  "wobbles" in the sample), and the catch-up pulling toward a fit that moves against the path.

**Found and fixed (2026-12-04, on `main`).** Two causes, one in the plan and one in the view:
- *The plan's hop.* A single note's hand positions were a four-fret frame plus one fret for the little finger, by
  fret count. Index at 12 with the little finger on 17 (81 mm on this neck, comfortable; the chart's own anchor
  says so) was never offered, so the plan went 12 → 13 → 12. `FingeringPlanner.Shapes.InTheFrame` now offers
  the little finger past the frame as far as `HandReach.Fits` says the hand reaches on this neck (one fret low on
  the neck, two where the frets are short), each further fret costing `LittlePast` again. The hand stays at 12.
  The sample's score is about neutral (shifts 188 → 186 and 186 → 184, hops 13 → 15 and 18 → 20, finger per fret
  from the chart's position 80.24 → 79.84 % and 80.65 → 80.27 %, repeated figures 83.6 → 83.1 % and
  84.3 → 83.9 %), the lint is identical.
- *The turn in one frame.* Not the little finger at all: the bend before it is braced by the thumb, and as the
  plan lets the brace go (`HandPose.Brace` 0.93 → 0 over 0.1 s) the palm's fit has two answers about as good, the
  braced hand (turned 28°) and the open one (−7°). Solved with the brace held at 1 or at 0 the fit doesn't move
  at all through these frames; with the brace fading it went from one to the other between 43.400 and 43.417
  (21.6° → 5.6° → −2.1°), the path smoothed that, the fingers came up short and the catch-up fired. Now, while
  the brace is between none and all, `NeckHand` solves both hands, turns the hand between them by the brace and
  solves the palm's place for that turn (`FrettingFit.TurnHeld`). (Lerping all four unknowns left fingers up to
  a tenth of their length short mid-way: 2 passages out of shape. The turn alone, with the place solved for it,
  has none.) At 43.4 s: no catch-up from 43.400 on, 3.7° a frame at most (was 4.3°, 7.9°, 3.7°).
- Hurricane's lead, whole song, before → after: jerks 1123 → 1104, twitches 40 → 37 (outside slides 14 → 11),
  starts and stops at a stroke 42 → 42, joint snaps 93 → 93, out of shape 0, off-fret 0, frames where a pressing
  finger can't reach 152 → 157; frames where the bracing thumb misses its place 289 → 314, worst unchanged at
  0.36 (the hand is between two grips for longer). 1.31 → 1.35 ms a frame (three solves instead of one while a
  brace comes or goes).
- Tried and dropped: the waiting finger's frame in `HandMotion.At` by millimetres of reach instead of fret counts
  (the little finger then waits at 17 instead of 16 before its note). Right in itself, but it didn't touch this
  moment's cause and on the whole song it measured worse (twitches 40 → 48, joint snaps 93 → 114, starts and
  stops 42 → 46). Left as it was.
- Proof against `main` (`prove.sh compare brace2 line2`): 42 of 552 stills changed, all of bends with the brace
  partly on (the bending hand a little differently turned; same fingers on the same frets; `facing-15` and
  `strings-05` looked at side by side); the keyboard, the synth and the lint identical; all tests pass.
- Not seen in play on Claude's side: stills at 43.30, 43.40 and 43.45 and the numbers only.
- Seen by the user in play the same day: "Looks great!"

### From the user's play-through (2026-12-04): Hurricane, Wanted Dead or Alive and Für Elise fine; Canon in D's left hand jumpy; no room before a piano piece's first note

**No room before the first note.** A score starts on its first note and a song without audio had no lead-in at all
(`main` has none either; nothing was found that the branch took away). Now `SongSession.LeadIn`: a song without audio
starts what is missing of `LoopLeadIn` (2 s) before its first note, at a negative time (`SilentClock`'s lead-in;
seeking and a stretch that repeats from the song's start reach back to it). The views already say "first note in
1.5s" then. Songs with audio are unchanged. Not played.

**Canon in D's left hand.** Not the palm's catch-up (decision 2: with the old rule the same song has 168 jerks and
109 twitches in the left hand, with the new one 100 and 83). The hand set off for its next place while a finger
still held its key: every bar the thumb holds D4 until the little finger strikes A2, 17 semitones away, and the
hand left 0.2 s early with the thumb stretched after its key by two finger lengths (`Shots --only keys --song
<Canon> --check`: 31 passages out of shape). Two rules in `KeyHandMotion`:
- a finger lets go for a key the hand can't span also when that key is struck as its hold ends (it only did when
  the key came during the hold), and early enough for the hand to travel there (`Travel` + `Strike`, at least
  `LetsGoBefore`);
- the hand leaves a place when the fingers it had down there are up (`_leaves`), not a touch after its last strike.

| left hand | Canon before | after | Für Elise before | after |
|---|---|---|---|---|
| out of shape (passages) | 31 | 22 | 73 | 68 |
| jerks | 100 | 52 | 616 | 547 |
| twitches | 83 | 53 | 119 | 85 |
| joint snaps | 336 | 287 | 733 | 755 |

The right hands barely change. The keyboard demo is slightly worse (jerks 8 → 12, twitches 2 → 3, joint snaps
19 → 21); stills: `keys-piano` and `keys-run` differ. Notes that are cut short this way sound shorter in the ghost's
playing only if something plays the holds (nothing does).

**Still there in Canon's left hand, open:** every 9.6 s the moment's own fit leaps while one finger holds and the
next comes down (4.77 s: 0.55 units in a frame; 5.35 s: 0.66), and the palm follows. The solve has two answers
there. With the thumb's stretch (0.5 to 0.8 of a finger at 4.6 to 4.8 s, F♯3 held while the little finger goes to
G2) these are the 22 passages left. Compare against `~/.cache/fretbuzz/prove/after-leave` from here on.

**The lead-in did not show (the user, same day):** the screens sought to 0 right after opening a song
(`ShellContext`) and on "restart" (`PauseScreen`), which threw the lead-in away; my test had only opened the
session. Both go through `SongSession.ToStart()` now, and the test does too. Not seen in the app: scripting the
Songs screen's keys to reach Play did not work.

**Canon in D, the user again (2026-12-04, after the fix):** still very jumpy; "at around 14 seconds there is a good
example. It looks like there's obviously a more fluent path there." That is the repeat of 4.77 s and 5.35 s (14.37 s
and 14.95 s: the moment's own fit leaping, the palm following). Noted, not worked on: the user wants the rest of the
refactoring first.

### More of packages 7, 8, 9 and 12 (2026-12-04, after the user's play-through)

All 552 stills, the dump, the listings and the hand checks identical (`after-leave` → `after-split`); the keyboard
hands of Canon in D and Für Elise measured identical; all tests pass.

- **Package 7, in part.** `HighwayView.Hands.cs` (1473 lines) is four files: the layout and the palm's path
  (`Hands.cs`, 601), the fretting hand (`Hands.Fretting.cs`), the picking hand (`Hands.Picking.cs`) and the finger
  numbers (`Hands.Labels.cs`). `NeckHand` (316 lines) is the palm's placement (217 lines) and four passes over a
  `LaidHand` value: `BendFingers`, `OpposeThumb`, `PutOnStrings`, `Probe`. An orphaned doc comment is gone.
  **Not done:** string states and finger places planned in Charts (off-fret as a Charts test), `Lay`'s fields
  becoming the `LaidHand`'s, the picking hand laid out before the strings. These change what is computed where and
  are the place to take up the two noted hand faults (Hurricane 43.4 s, the catch-up against the path).
- **Package 8, in part.** `KeyHandMotion`'s constructor is five named passes (`Collect`, `LetGoForItsNext`,
  `LetGoForTheHand`, `Homes`, `FreeToLeave`) over a `Moment` record instead of 110 lines inline with a five-tuple.
- **Package 12.** `Thresholds`' nine presets name their eight arguments.
- **Package 9.** `scripts/prove.sh` lists every text key a screen asks for by name that no string table has
  (`texts-missing.txt`, must stay empty; it is). Keys glued from a prefix (`"role." + ...`, nine prefixes) are not
  checked: they are the remaining "structure, not strings" item there.

**Not started:** package 11 (the engine's shape, ABI 13): it needs the cable for the muted probe.

### Package 11, in part: the engine's inputs as strips (2026-12-04, the cable plugged in)

The ABI stays 12. All tests pass; the quick proof (dump, listings, effect hashes, the rendered file) is identical.
The muted probe on the Real Tone Cable (`Fretbuzz.Probe --native --frames 128 --mute run`, the native engine
republished each time), before and after, two 15 s runs each: running, 0 late, 0 skipped, 0 xruns, callback p99
5 µs (max 51 to 71 µs both ways), 6.67 ms, 0 bytes allocated, no collection. **Not heard**: the probe is muted and
has no chain; the chain switch, the feed and the note source are covered by the engine's tests only.

- `InputStrip`: an input's gain, chain and pending chain, switch fade, feed, note source and voice, backend input
  and meters are one object per input (made up front) instead of twelve parallel arrays in `EngineCore`, and the
  per-input block of `Process` is `InputStrip.Process` (moved as it was). `EngineCore` is 512 lines (614).
- `EngineCore.Unpublish`: the one way a pointer published to the audio thread is taken back (clear the slot, wait
  for the callback's boundary, then free), for taps, the song, feeds and note sources (four copies).
- `SeqLock` (`Audio.Engine.Abi`): the sequence lock of `NativeFloatRing`'s block time, `SongStream`'s clock and
  the drift compensator's fill stamp (three copies).

**Not done, and why:** feeds and notes as one "input source" and a lasting input mapping change the C ABI and the
engine's interface for tidiness only, with nothing to hear the difference by; `BlockInstances<T>` and a shared
CLAP/VST3 base touch the plugin hosts, whose real plugins are not installed here to run; a backend stream helper
would want the Wine smoke test and real Windows. The ring headers (`NativeFloatRing`, `NativeNoteRing`) still each
lay out their own.

**Heard by the user (2026-12-04):** "played around, sounds good": the guitar through the app with a tone on and
tones switched, on the engine with the input strips.

### The rest without package 7 (2026-12-04, the user: "leave package 7 open now then and do the rest")

All tests pass; dump, listings, effect hashes and all 552 stills identical (`rest2` against `after-split`). The
Settings screen was opened once on a scratch configuration with a scripted key. **Nothing here was played.**

- Package 10: `SongList.Shown` (AppCore) decides which songs the list shows and in what order (search in title,
  artist and album, "playable as set up", by title or by artist); `SongsScreen` draws it. `StartOptions` reads the
  command line and the `FRETBUZZ_*` switches once (they were read in `Program`, `AppWindow`, `AppLoop` and
  `UiGallery`, the vsync switch three times).
- Package 9: `Strings.Fill` is the one way a screen fills a sentence's places, formats included
  (`{cents:+0;-0}`); the setup feedback's `string.Format` with numbered places and the take feedback's
  `.Replace` chains use it.
- Package 6: the picking hand's visits to the neck are their own part of the motion (`HandMotion.Taps.cs`).
- Package 8: `ChartHud.Draw` is the one order of the words over a chart's picture; the guitar's view hands it the
  name of a chord picked note by note, each view the place of the verdict's word.

**Looked at and left:** `SincTable.Read` for the two polyphase readers. One is mono over pointers on the input
device's thread (the drift compensator), the other stereo over arrays (song audio); what they share is six lines of
arithmetic, and a shared reader would put a call or a generic into the loop that the latency depends on.

**Still open after this** (each needs nothing from the user, none changes what is seen or heard): `Texts` ordered
per screen; song folders, guitar navigation run by the
window, theory assembled in `ReferenceScreen`, `Gui` master/detail, `LevelMeter`, standard hints, pedal colours by
category; `KeyMoments`, `KeyHandMotion` as passes, `KeyOddity`, the `Keys*` names, shared demo scenes; keys and
progressions as records; `Plucking` split from its motion; `CollectHolds`' merge rules. **Open on purpose:** package 7's
remainder (finger places planned in Charts) and the ABI-changing half of package 11.

### Package 9: sentences in one piece (2026-12-04)

75 sentences that screens glued together from table words and values (`$"{T("songs.scanning")} {done} / {total}"`)
are one template each with named places (`"Scanning {done} / {total}"`), filled by `Strings.Fill`. A script built
each template from the old line and the table's English, so the words are the same letter for letter (the app
formats numbers the same on every machine: `InvariantGlobalization`); 20 keys that were only fragments ("sync points",
"and on", "sound", "picture") are gone. No key is missing (`texts-missing.txt` empty), all tests pass, the quick proof
is identical; the Songs and Details screens were looked at on a copy of the settings.

**Left as they were:** a label with its value (`"{label}: {value}"`, about 30), a widget's `##id` after its words,
four lines written into a buffer every frame without allocating (the pause and play score lines, the tuner's string,
the sync screen's reading), the sync screen's pitch sentence (singular and plural halves) and "1 parts" (the templates
have no plural forms yet).
