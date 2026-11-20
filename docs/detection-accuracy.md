# Detection accuracy tests

Note detection (`Fretbuzz.Analysis.Detection`: `NoteVerifier`, `Thresholds`, `DetectionPreset`) is tuned by
measurement. `tests/Fretbuzz.Detection.Tests` keeps those measurements from sliding when the engine is changed:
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

Each rate is the percent of right decisions, per strictness (lenient, normal, strict) and group size (single note,
dyad, chord of three or more). A kind with fewer than 20 checks is left out.

## The two tests

- **Synthesized passages** (always runs): plucks made by `Benchmark/Synthetic.cs`: an arpeggio over a ringing
  open D, a quick pentatonic run, slow single notes, strummed open chords, power chords. Easier than a real guitar,
  so it catches a rule that broke, not one that got slightly worse. Tolerance: 2 points under the baseline.
- **GuitarSet** (runs when the dataset is there, otherwise skipped): players 03-05, every fifth take. Tolerance:
  1 point under the baseline, and never under the floors in `AccuracyTests.Floors`.

GuitarSet (Xi et al. 2018, CC BY 4.0, Zenodo 3371780) is not in the repository. The tests look for the mono pickup
mix and the annotations in `~/.cache/fretbuzz/datasets/guitarset` (`annotation/`, `audio_mono-pickup_mix/`), or
where `FRETBUZZ_GUITARSET` points.

## Working with it

```sh
dotnet test tests/Fretbuzz.Detection.Tests                                    # compare with the baseline
dotnet test tests/Fretbuzz.Detection.Tests --logger "console;verbosity=detailed"   # see every rate and its change
FRETBUZZ_UPDATE_BASELINE=1 dotnet test tests/Fretbuzz.Detection.Tests         # accept the new rates
```

- A change to the detection that makes a rate fall by more than the tolerance fails the test and names the rate.
- When the change is meant (a trade, or an improvement to lock in), rewrite the baseline and commit
  `detection-baseline.json` with the change: its diff is the change in accuracy, reviewable like code.
- The floors are not rewritten by that. They say what the game needs (for instance: playing something else is
  rejected at least 85 % of the time for single notes under the lenient rules). Lower one only as a decision.
- To explore, not to guard: `spikes/S4.Detection --study` prints the same rates for all of GuitarSet with the
  spread of every feature (`EVERY=4` for every fourth take, `RING=seconds` for the look-back of ringing notes), and
  `tools/Fretbuzz.Takes` replays the user's own recordings (`--wait`, `--follow`, `--transcribe`, `--levels`).

## Where it stands (2026-11-20, the baseline)

Lenient rules on the GuitarSet subset, percent of right decisions:

| | played | played, quick | fret off (±1 / ±2) | other note | overtone | not struck |
|---|---|---|---|---|---|---|
| single notes | 92.2 | 86.5 | 97.1 / 97.8 | 90.2 | 78.6 | 85.7 |
| dyads | 77.6 | 67.5 | 96.2 / 96.2 | 85.5 | 79.5 | 81.8 |
| chord notes | 85.6 | 76.2 | 96.1 / 95.1 | 81.8 | 78.3 | 78.3 |

The weak spots are plain: true notes in quick passages, and dyads and chord notes altogether. Tried and not
adopted: telling the verifier which chart notes still ring (`ExpectedGroup.Ringing`, `Checks.DefaultRing`): 1-2
points more true notes for 5-6 fewer rejected wrong ones.

The tests take about 75 s. The project references the detection code as its Release build whatever the
configuration (unoptimized, the same run takes over six minutes).

## What it does not cover

- The user's own guitar and cable: the takes in `~/Music/Fretbuzz/Takes` are not in the repository.
  `tools/Fretbuzz.Takes` reports on them.
- Holds (sustain, bend, slide end, tie) and techniques: `TechniqueTests` in `Fretbuzz.Analysis.Tests`.
- Timing of the player against the song, and the wait mode's rules: `Fretbuzz.Game.Tests`.
