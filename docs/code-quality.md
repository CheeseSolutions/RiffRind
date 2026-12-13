# Code qualities to keep

These are the qualities the user wants kept through future work. They were collected from the two global reviews (`work/milestones/cleanup-2.md`, `work/milestones/cleanup-3.md`). Each one names what went wrong before it was written down. ADR 0011 says which project owns what. This page says how to keep it that way.

## 1. One source of truth per rule

Write a rule, formula, constant or curve once. Put it in the lowest layer that more than one place needs it from. Everything else calls it.

**Before you write a threshold, window, curve or table, search for the existing one.**

Where things live now:

| What | Where |
|---|---|
| Hand rules | `Music.FretHand` |
| Finger reach | `Music.HandReach` |
| A neck's frets in millimetres | `Music.Guitar.HandReach.Wire` / `FretWidth` (the heel: `Charts.Guitar.Hands.RealNeck`) |
| Struck-together window | `Songs.Part.Together` / `StruckTogether` (`Chart.Together` is the same constant) |
| Ties | `GuitarPart.TiedFrom` (`PartNote.TiedFrom` for anything that hears pitches) |
| A staccato note's end | `GuitarNote.StaccatoEnd` |
| Pedal spans from a file's marks | `PedalSpan.FromMarks` |
| A move's time | `Charts.Hands.HandTiming.Move` |
| Forces on strings and fingers | `Music.Guitar.StringForces`, `HandStrength` |
| Keys in millimetres, a hand's span | `Music.Keyboard.KeyLayout`, `KeyReach` |
| Cents | `Notes.Cents` / `Notes.Ratio` |
| A guitar part's chart | `ChartFactory.Make` (the game and the tools) |
| Planner costs | `FingeringPlanner.Costs.cs` |
| Bend, slide and vibrato curves | `GuitarNote.BendAt` / `FretAt` / `VibratoAt` |
| Easing | `Songs.Easing` |
| Chord spelling | `ChordSymbol.Name(MusicalKey)` |
| Scales and qualities | named `Scale` and `ChordQuality` |
| Tunings | `TuningPresets` |
| Pitch | `Notes.Frequency` / `Midi` |
| Technique verdicts | `TechniqueLimits` |
| DSP building blocks | Dsp primitives |
| Lighting | Render `Lighting` |

What went wrong before:
- The "finger per fret" rule was written five times with three different reaches.
- There were three bend curves.
- Chords were spelled by four different rules, so the same chord read "D♯" in play and "E♭" in a lesson.
- Slide and vibrato were drawn one way and synthesized another.

**A copy that drifts is a bug waiting to happen.** When you find one, merge it right away: don't leave it for the next cleanup.

## 2. What is drawn is what is heard is what is judged

The highway, the synth (`PartSynth`), detection, the ghost hands and the lessons must read the same model of a note. That covers its bend, slide, vibrato, timing and fingering.

When two of them disagree, pick one version (the user chose the highway's for slides and vibrato) and make everyone else read it.

## 3. Layers decide only what is theirs (ADR 0011)

| Layer | Owns |
|---|---|
| Music | Pure theory and hand rules, for any tuning or instrument. No dependencies. |
| Songs | The chart's own facts. |
| Charts | What a chart means for a player and a hand. Plans once per chart. |
| Play | A song being played: the session, judging, practice. |
| Views | Drawing only. They read plans; they don't make hand or timing decisions. They are frame-rate independent and allocate nothing per frame. |
| AppCore | Decisions: sessions, pass and score, progress, settings. It returns kinds and numbers, not words. |
| App | Screens draw and supply the words. Theory doesn't belong here. |
| Analysis | Pure. It writes no files. |

The audio thread rules in `CLAUDE.md` apply on top of this.

## 4. Structure, not strings

Pass `MusicalKey`, `Scale` and `ChordSymbol`, not "E minor" split at a space or a check like `EndsWith(" minor")`.

User-visible text is whole-sentence templates in the string table, filled by `ShellContext.T(key, args)`. Never glue sentence fragments together in code.

## 5. Named, documented constants

- Every weight, threshold and timing in a heuristic has a name and a one-line reason.
- There are no loose `0.35`s and no unnamed `dt < 0.25` conditions.
- A constant used as both a bonus and a penalty is really two constants.

## 6. Refactor when it gets hairy, don't add another case

**Stop and redesign** instead of adding the next special case when you see any of these:
- a function grows a third special case;
- a condition grows past four or five terms;
- a function reaches about 100 lines of early-outs;
- the same rule turns up with different tolerances;
- a fix has to be made in two places;
- a second report comes in about the same mechanism.

When that happens:
- Name the concept.
- Give it one home (see §1).
- Split the long function into named passes.
- Prove the refactor kept the behaviour (see §8).

The wait mode took four rounds of patches before its redesign fixed it. Rebuilding the design is cheaper than patching it.

## 7. New models beside the old ones

When a more realistic model is added, it goes in as an option next to the classic one, and the default output stays unchanged. Examples are the detection presets, the fingering styles (`FingeringStyle.Rock` default, `Classical`) and the fret spacing (a real neck's by default since the user chose it, the classic wide highway as "Frets drawn wider"). The classic finger-per-fret reach was an exception: Fingering 2 replaced it at the user's request, with both measured first.

Measure both, write down the numbers, and let the user choose.

## 8. Prove it

| After a change to | Check with |
|---|---|
| A refactor (it must not change behaviour) | `scripts/prove.sh capture before`, then `capture <name>` and `compare <name>`: dump, fingering and keys listings, theory, synth WAV, effect hashes, the drawn hands' check (off-place fingertips 0) and every still (`QUICK=1` leaves the pictures out) |
| The planner | `Takes --fingering <song> --score` / `--check` on Hurricane and the library sample |
| Detection | `tests/RiffRind.Detection.Tests` against the baseline |

- Any visible or audible change is listed as one.
- Anything not heard or not seen by the user is said so.

## 9. Periodic global reviews

Every few features, review the code globally for the problems above: duplicates, drift, decisions in the wrong layer, case-bashing. Fix them in packages, one commit each, each package proven as in §8, and record the result in a `docs/cleanup-N.md`.
