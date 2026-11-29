# Cleanup 3: rules written once

Branch `cleanup-3` (2026-11-29), asked for by the user. It is a review of everything since cleanup 2, above all the code
that works out finger placement and the music theory the lessons build on.

**The layers between projects held:**
- Game plans once per chart, and the views only read the plan.
- Music depends on nothing and works for any tuning.
- Learn's steps are plain records.
- The new effects reuse the DSP primitives.

**The problems were inside the layers:**
- Hand rules were written in several places and had drifted apart.
- The planner and the motion were long case lists with unnamed numbers.
- The theory had four ways to spell a chord, and they disagreed, so a chord could read differently in play and in a lesson.
- There were three bend curves.
- The lesson screen made decisions itself.
- Copies were left in the DSP and in the shaders.

There are six packages, each one commit.

Unless a package says otherwise, nothing here changes what the player sees or hears. Two checks guard that:
- `Takes --dump` is byte-identical before and after. It covers theory, fingering, and hand poses every 10 ms over 17
  songs and every lesson chart.
- The stills catalog and every lesson still are pixel-identical.

## 1. Bugs and quick fixes

- **Numerals go both ways for every chord kind on every root.**
  - `FromNumeral` is the inverse of `ChordQuality.NumeralSuffix`. Before, 7♯9, 7♭9 and sus chords on minor degrees didn't come back.
  - In a minor key, the diminished seventh counts from the raised seventh in both directions. In A minor, G♯dim is vii° and Gdim is ♭vii°. Before, vii° read back as Gdim.
  - A test checks the round trip for every key, kind and root.
- The Reference builds its interval sound when the choice changes, not every frame.
- **Learn cards** ask for a lesson's song links (`Lesson.Links`) without building the lesson. Progress is read once per row.
- **A unit's review** builds its lessons through `Lesson.Build`, so their chords are fingered the way the lessons finger them.
- `SettingsStore.ToneSeatOf` is the one rule for which seat's tone plays a player's sounds.
- `PartAudition.Update` runs from `AppHost.Update`, instead of a getter that pumped state.
- **LearnIndex** no longer loses a rescan that is asked for while a build is finishing. `Curriculum.English` is lazy.
- The hand's resting string no longer depends on the frame rate.

## 2. One set of hand rules

- **`Music.FretHand`** holds:
  - the pair rule: frets in order, one finger per fret plus one stretch;
  - when a barre is legal;
  - the index finger's fret;
  - which note places the hand.

  The chord book (`ChordFingerings`), the planner and `HandMotion` all ask it. The chart's fingers keep their extra
  fret as `FingeringPlanner.ChartSlack`.
- **`ChartData.Together`/`StruckWith`** is one "struck together" window for Game. Before, there were three constants and several loose literals.
- **`Game.Hands.RealNeck`** is the real neck's size (648 mm scale, fret width, fingertips per fret). `HandMotion` and the view's hand stretch both use it.
- **`ChordFingerings.Settle`** (with the `ByFrets` comparer) is the one way to go from a played chord sequence to fingers chosen together. `Arpeggios` and Learn's `ChordVocabulary` each had a string-keyed copy. `HeldChord` now carries a `ChordFingering`.
- **The planner is split by job:**
  - `FingeringPlanner.cs`
  - `.Costs.cs`: every weight named and documented in one place
  - `.Holds.cs`
  - `.Move.cs`
  - `.HeldShapes.cs`

  `Known` was used as a bonus, a penalty and a double; it is now split into `KnownShape`, `OtherWay` and `AgainstChart`. The finger cost is written once.
- **`HandMotion`'s constructor** is split into its passes: `CollectHolds`, `AddHelpers`, `LetGoBehindOthers`, `LetGoWhenDone`, `ShiftTogether`, `Visits`. Every timing has a name.
- **`Fingering`:**
  - read-only span getters;
  - `Picking` is renamed `Tapped`, because it clashed with `ChartData.Picking`;
  - `Thumb`/`None` instead of 0/-1.

  The views' no-hands presses and finger labels share one `HeldDown` fade.

The dump is byte-identical. One catalog still differs by 2 pixels, because the hand stretch now reads the fret width in double precision.

## 3. One theory

- **Named scales and chord kinds.**
  - Scales: `Scale.Major`, `NaturalMinor`, the pentatonics, the modes and so on, plus `Scale.Of(key)`, `Scale.Named` and `Scale.SoundsMinor` (the one "sounds minor" rule).
  - Chord kinds: `ChordQuality.Minor`, `Dominant7`, `Triad(minor)` and so on.

  The scale arrays that were re-typed in Harmony, ScaleShapes and five lesson files are gone, and so are the lookups by name string.
- **One spelling.** `ChordSymbol.Name(MusicalKey, signs)` spells a chord by the degree its numeral names; `MusicalKey.DegreeOf` is shared with `Harmony.Spell`.
  - A slash chord's bass is spelled as a chord tone when it is one.
  - The suffix is written with ♭/♯ (`ChordQuality.Written`), and `Parse` reads it back.

  This replaces the `Spell + Suffix` copies in lessons, figures and the Reference, `T8.Pretty`, and `chord.Name(key.PrefersFlats)` in the game.
- **Chord-tone degrees** come from one rule that knows the chord (`ChordQuality.Degree`: ♯5, 9, 𝄫7). The game's arpeggio labels, the Reference and T10 all use it.
- **Shared and moved code:**
  - `ChordSymbol.SameChord` is shared by Find and QuizRun.
  - `ChordVoicings` (rooted, stacks, shells, drop 2) and `ScaleShapes.ThreePerString` moved from lessons into Music.
  - The circle of fifths (`Reference.Wheel`) moved from App into Learn.
- **Structure instead of strings.**
  - `ScalePhrase` carries `Root` and `Scale`.
  - `SectionFacts.Key` is a `MusicalKey`.
  - The index's tunings are preset names (`TuningPresets.Like`/`Standard`). The learn index is at version 6 and rebuilds once.
- `Shuffled` is the one helper for the lessons' random orders; there were 31 copies.

**Visible:**
- **Chords outside the key are spelled for the key:** B♭5 as ♭VI of D (was A♯5), E♯m7 as ♯iv7 of B, C♭7 as VI7 of E♭ minor.
- Suffixes are written m7♭5 / 7♯9 / 7♭9 in the game too.
- Scale names' roots are spelled as the key spells them.
- Chord-tone degrees show ♯5 and 9.
- Song links show preset tuning names.

## 4. Lessons: AppCore decides, the screen draws

- **`LessonSession` (AppCore)** owns:
  - the step and its watch, try or quiz run;
  - pass and score, with one default threshold (`Step.DefaultPass`);
  - progress writes;
  - how a song link opens for practice (`PracticeStart`, the speed rule);
  - the seat.

  `LessonScreen` only draws, with one drawer per step kind.
- **Learn's model:** `Question.AnswerFigure`, and `Figure.Sounding`/`Marks` moved from App.
- **One bend curve:** `Note.BendAt`/`PreBent`/`PreBend` in Songs. The highway, `PartSynth`, the lesson's live bend meter, `HandMotion`, `DetectionPlan` and `Track.Pitch` all use it. Before, there were three curves and four pre-bend tests with two tolerances.
- **One set of technique limits** (`TechniqueLimits`: bend, vibrato, tremolo, mute) for the take feedback and the live meter.
- **Words:**
  - The lesson screen, the technique feedback and the key signature use whole sentences with `{placeholders}` (`ShellContext.T(key, args)`), instead of fragments glued together in code.
  - `LinkLine` uses `SongLink.SectionKind`.
- **Song tones:** `SongTones` lists a tone's choices (the gear's own, the chart's, the library's) and says which one plays. The screen no longer works this out from dropdown positions.
- **Necks:** `NeckSettings` ↔ `NeckShape` in both directions in one place (`Panels/Necks`).
- **`Song.Steady`** is shared by `ChartBuilder` and `DemoChart`.

**Visible or audible:**
- The live bend meter aims at the eased curve the highway draws. Before, it used straight lines between the points.
- The live bend meter turns green within 20 cents, like the take feedback. Before, it used 15.
- **Unheard:** the synth now follows the shared curve. It rises into a bend whose first point comes after the attack, and it bends a note that has only a largest bend.

## 5. One of each in the DSP and the lighting

- **Dsp primitives:**
  - `ReadHead`: Delay's and TapeEcho's crossfading read head;
  - `OnePole.Lowpass`/`Follow`;
  - `DcBlocker`: Drive and AmpSim;
  - `Rt60.LoopGain`: Reverb and Spring;
  - `Allpass`: Phaser and Vibe;
  - `FilterBank`: CabSim, AcousticSim, GraphicEq.

  The equalizer keeps its named filters: each can be switched on or off.
- **Bit-identical:** `fbbench render` (128 hashes, every effect at several settings) is the same before and after. The engine was republished, and the ABI is unchanged.
- `TechniqueMeter` uses `Music.Notes` for pitch and frequency.
- `RocksmithTones` still picks amp voices and cabinets by position, because Formats doesn't see the effects. A test pins those orders.
- **Render:** one `Lighting` (GLSL `Diffuse`/`Fog`/`Faded` plus its uniforms) serves `BoxBatch`, `CapsuleBatch` and `BodyBatch`, each with its own amounts. The stills are pixel-identical.

## Follow-ups (asked for by the user after the six packages)

1. **The technique tour is retired** (`tools/Fretbuzz.TechniqueTour`; Learn's P lessons replace it). `Easing` moved from Game to Songs. One standard-tuning lookup: `TuningPresets.StandardPitches(instrument, strings)` and `Named` replace the hand-typed tunings in the Rocksmith and RB3 importers, `DemoChart`, `LessonContext.Standard`, the curriculum and the sync tool. `Notes.Frequency`/`Midi` replace the copies in Takes and in tests. The detection benchmark's synthesizer keeps its own: it feeds the baseline.
2. **One slide and one vibrato, the highway's.** `Note.Slides`/`SlideShare`/`FretAt` and `Note.VibratoAt` (5.5 Hz, swelling in over 0.2 s, upward only) in Songs; the highway (ringing strings, gem rides, tails, lifts) and `PartSynth` read them. **Audible, unheard:** the synth's slides now glide on the highway's eased curve; a slide to an open string no longer moves (as drawn); vibrato pushes the pitch up to 0.4 semitones and back, no longer around the note. Stills and dump identical.
3. **How far the fingers reach, two ways** (`Music.HandReach`). `HandReach.Frets` is the classic rule (a finger per fret and one more, anywhere; the default, unchanged output). `HandReach.RealHand(instrument, size)` measures in millimetres on the instrument's neck (guitar 648 mm, bass 864 mm): the hand spans what the classic rule gives at its reference fret on a guitar (small: 5th, about 100 mm index to little finger; medium: 3rd, 112 mm; large: 1st, 126 mm), so it reaches fewer frets at the nut and more up the neck (at most `MostBeyond` = 2 more), and fewer on a bass (index to little finger over two frets low on the neck, the bass player's 1-2-4). A stretch is charged only when it is wider than a finger per fret at the reference fret. Chosen per profile (`Profile.Hand`, Profiles → Highway look → "Fingers reach"); `ChartData(song, track, hand)`, players on a part share its chart only with the same hand; lessons and the Look preview use the player's. The drawn hand (`RealNeck`, `HandMotion.Room`) keeps the 648 mm guitar neck. `tools/Fretbuzz.Takes --fingering ... --reach frets|small|medium|large`.

   Measured blind over the dump's 17 files (fingers as the chart's / hand within a fret / `--check` faults): classic 80.13 % / 94.86 % / 696; small 79.73 % / 94.95 % / 695; medium 79.65 % / 94.95 % / 698; large 79.37 % / 94.94 % / 696. Hurricane's lead 98.6 % classic, small and medium, 96.3 % large. The planner's costs were tuned on the classic rule; Rocksmith's charts finger like it, so agreement isn't the measure of a real hand. Not checked in play.

## Not changed, on purpose

- `ChordGuesser` and `ChordNamer` stay separate, as cleanup 2 decided.
- The planner's cost model and its choices: they are only restructured and named.
- `Fingering`'s parallel arrays, which the per-frame reads need.
- `Links.Of` still lets each lesson choose "plain sections first" (E4.1 has a value of its own).
- The technique tour tool keeps its own chart model.
- `DemoChart` keeps its own extended-range tunings: they are a demo's, not presets.
