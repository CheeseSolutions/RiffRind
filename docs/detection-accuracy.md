# Detection accuracy tests

Note detection (`RiffRind.Analysis.Detection`: `NoteVerifier`, `Thresholds`, `DetectionPreset`) is tuned by
measurement. `tests/RiffRind.Detection.Tests` keeps those measurements from sliding when the engine is changed:
every rate is held against a checked-in baseline, and the ones the game depends on against fixed floors.

## What is measured

A take with known notes becomes checks (`Benchmark/Checks.cs`), which run through the verifier as the game runs it:
streaming, anchored on the player's onset within 100 ms, told which chart notes rang just before.

| kind | the verifier is asked for | right decision | what it stands for |
|---|---|---|---|
| `pos` | the note that was played | accept | hit rate |
| `pos-quick` | the same, notes less than 0.18 s from their neighbour | accept | fast passages |
| `w1`, `w2` | the pitch one or two semitones off | reject | a wrong fret |
| `other` | the pitch 3 to 9 semitones off | reject | playing something else |
| `over` | the pitch an octave or a twelfth above | reject | a ringing low string has these as partials |
| `notstruck` | the same notes 250 ms later, nothing played near | reject | a note that only rings on |
| `rings` | a note from the 0.65 s before (not struck again) at the next group's attack | reject | a skipped note of an arpeggio, still ringing |

Each rate is the percent of right decisions, per strictness (lenient, normal, strict, and "Wait": practice waiting
for the note, `DetectionPreset.Deliberate`, which also needs an attack within 100 ms) and group size (single note,
dyad, chord of three or more). A kind with fewer than 20 checks is left out.

## The two tests

- **Synthesized passages** (always runs): plucks made by `Benchmark/Synthetic.cs`: an arpeggio over a ringing
  open D, a quick pentatonic run, slow single notes, strummed open chords, power chords. Easier than a real guitar,
  so it catches a rule that broke, not one that got slightly worse. Tolerance: 2 points under the baseline.
- **GuitarSet** (runs when the dataset is there, otherwise skipped): players 03-05, every fifth take. Tolerance:
  1 point under the baseline, and never under the floors in `AccuracyTests.Floors`.

GuitarSet (Xi et al. 2018, CC BY 4.0, Zenodo 3371780) is not in the repository. The tests look for the mono pickup
mix and the annotations in `~/.cache/riffrind/datasets/guitarset` (`annotation/`, `audio_mono-pickup_mix/`), or
where `RIFFRIND_GUITARSET` points.

## Working with it

```sh
dotnet test --project tests/RiffRind.Detection.Tests                                  # compare with the baseline
dotnet test --project tests/RiffRind.Detection.Tests --output detailed        # see every rate and its change
RIFFRIND_UPDATE_BASELINE=1 dotnet test --project tests/RiffRind.Detection.Tests       # accept the new rates
```

- A change to the detection that makes a rate fall by more than the tolerance fails the test and names the rate.
- When the change is meant (a trade, or an improvement to lock in), rewrite the baseline and commit
  `detection-baseline.json` with the change: its diff is the change in accuracy, reviewable like code.
- The floors are not rewritten by that. They say what the game needs (for instance: playing something else is
  rejected at least 85 % of the time for single notes under the lenient rules). Lower one only as a decision.
- To explore, not to guard: `tools/spikes/S4.Detection --study` prints the same rates for all of GuitarSet with the
  spread of every feature (`EVERY=4` for every fourth take, `RING=seconds` for the look-back of ringing notes), and
  `tools/RiffRind.Takes` replays the user's own recordings (`--wait`, `--follow`, `--transcribe`, `--levels`).

## Where it stands (2026-11-22, the baseline)

Lenient rules on the GuitarSet subset, percent of right decisions:

| | played | played, quick | fret off (±1 / ±2) | other note | overtone | not struck | skipped, ringing |
|---|---|---|---|---|---|---|---|
| single notes | 90.9 | 83.8 | 97.6 / 98.2 | 93.0 | 79.9 | 89.2 | 89.6 |
| dyads | 75.6 | 64.7 | 96.4 / 96.5 | 87.1 | 80.0 | 84.8 | 66.4 |
| chord notes | 84.9 | 76.0 | 96.3 / 95.2 | 82.5 | 78.5 | 84.6 | 61.8 |

2026-11-22: the `rings` check was added after the user's arpeggio let skipped notes through: before the `Fresh`
rule a still-ringing note was accepted at any other string's attack about half the time under every preset. `Fresh`
(the pitch's partials must rise at the attack nearly as much as those of the most-risen other pitch sounding; -25 dB
lenient, -20 normal, -15 strict, dyads 5 dB looser) cost 1.3 points of true single notes and 4 of dyads (dyads then
got the looser value) for 40 points of skipped notes. The weak spots stay: quick passages, dyads, chord notes.

2026-11-25: the wait rules took other notes of a scale: the octave above passed 78-88 % of the time, the fifth above
13 %. `NoteFeatures.Super` (the note's partials a higher note lacks, against those it shares) and a firmer `Sub`
for the wait rules only: octave above under 1 %, fifth 1 %, true single notes 0.4-1.5 points fewer (P2, fourth
round). The "Wait" rows' true-note rates on GuitarSet are low (single 75 %, dyads 39 %) because its takes are quiet
for the 25 dB level a deliberate note needs, not because of the pitch rules.

2026-11-25, later: the wait rules took a note still ringing as played again at any small attack (a click of fret
noise). `NoteFeatures.Rise` (its own partials' rise at the attack) must be >= 3 dB for single notes, >= -1 for dyads
and chords (`Thresholds.PartialRise`).

Tried and not adopted: telling the verifier which chart notes still ring (`ExpectedGroup.Ringing`,
`Checks.DefaultRing`): 1-2 points more true notes for 5-6 fewer rejected wrong ones.

The tests take about 75 s. The project references the detection code as its Release build whatever the
configuration (`AdditionalProperties`, which also holds in a whole-solution build; unoptimized, the run takes over
six minutes).

## What it does not cover

- The user's own guitar and cable: the takes in `~/Music/RiffRind/Takes` are not in the repository.
  `tools/RiffRind.Takes` reports on them.
- Holds (sustain, bend, slide end, tie) and techniques: `TechniqueTests` in `RiffRind.Analysis.Tests`.
- Timing of the player against the song, and the wait mode's rules: `RiffRind.Game.Tests`.
