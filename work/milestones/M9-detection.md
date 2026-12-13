# M9: Detection engine

The Play tab now listens. Each charted note, chord and technique is checked against the guitar's DI while the song plays, and the highway and tab show hits and misses. Built on S4's score-informed verification ([S4 report](../../docs/spikes/S4-detection.md)): the chart says what should sound, and detection only checks whether it did.

## Using it

- **Calibration tab, "Guitar for note detection"** (once per guitar and input): 2 s muted for the noise floor, then each string open and at the 5th fret. Saved as a guitar profile (`Settings.Guitars`, `ActiveGuitar`). The Play tab uses its noise floor and tuning offset when it was measured on the same input.
- **Play tab:**
  - **detect notes** turns detection on (the input is the tuner's input);
  - **strictness:** Lenient (default, the user's choice), Normal, Strict;
  - the score line: hits, streak, accuracy, techniques;
  - **record take** writes the DI and an alignment file to `<recordings>/Takes` for tuning (below).
- **Feedback:** a hit flares white and green and lights the string; a miss flashes red and leaves a dark-red gem. The tab colours numbers green/red. Holds tint the tail. Early/late is shown under the streak.
- **Technique tour (retired in cleanup 3: Learn's P lessons replace it, the tool is gone; kept as the record of how M9 was verified):** `dotnet run -c Release --project tools/RiffRind.TechniqueTour` writes "RiffRind Technique Tour" into `~/Music/RiffRind/Songs`: 17 lessons at 70 bpm, each "get ready" (2 bars), "listen" (2 bars, played for you, not scored), "your turn next" (1 bar), "your turn" (2 bars), plus a README on the notation. `--take` adds a perfect synthetic take.

## How it works

- **`NoteVerifier`** (`RiffRind.Analysis.Detection`) runs on the `LiveDetector` thread, never on the audio thread. `PlayDetection` queues what the chart expects about 0.6 s ahead, built by `DetectionPlan` (Views):
  - **attack groups:** the notes struck together; dead notes and pinch harmonics only need an attack (`GroupKind.Onset`); natural harmonics are checked at their sounding pitch;
  - **holds** (`ExpectedHold`): a pitch that must still sound at a moment: late in a sustain, at each bend arrival, at a slide's end, on a tied note.
- **An attack** is anchored on the player's onset within ±100 ms of the chart, then judged on harmonic salience after it (shared partials skipped), its margin over pitches ±1–2 semitones away, and whether it was struck now (onset, salience rise, partial energy jump). Thresholds per group size and strictness come from S4 on GuitarSet.
- **The analysis window** after an attack is 46 ms, or 10 periods of the group's lowest note (up to 120 ms). Low chord notes' partials are a few Hz from their neighbours', and a shorter window smears them together.
- **Holds** use a window of about 10 periods of the held note (46–120 ms), moved with their attack's measured timing. Thresholds are provisional.
- **Level gate:** nothing counts below 6 dB over the input's noise floor (from calibration, or the 1st percentile of 10 ms blocks over 30 s), so silence never passes.
- **Verdict timing:** an on-time attack is judged about 80 ms after the note (about 155 ms for a low E chord); otherwise about 230 ms after, once a late attack is ruled out. Effects are timed from the verdict.

## Tuning with takes

`dotnet run -c Release --project tools/RiffRind.Takes -- [takes folder or .json] [--misses] [--false] [--omitted]` replays takes through the verifier at every strictness. Per technique, it reports how much of what was played is accepted, and how often wrong versions (±1/±2 semitones, unbent, not slid) are rejected.

## Measured

- **GuitarSet, players 03–05, streaming** (`tools/spikes/S4.Detection <dataset> --streaming`):

  | Strictness | Single notes: hit / ±1 rejected | Chord notes: hit / ±1 rejected |
  |---|---|---|
  | Lenient | 97.5 % / 92.9 % | 98.4 % / 82.2 % |
  | Normal | 95.4 % / 94.8 % | 96.8 % / 92.4 % |
  | Strict | 90.9 % / 98.8 % | 88.7 % / 98.6 % |

- **The user's tour take** (2026-11-17, Real Tone Cable):
  - Normal: singles 100 %, chords 100 % (±1 rejected 94 %).
  - Every harmonic, slide, tied note and dead note was accepted. One of four bend holds missed: the note had already stopped.
  - Most of the misses were real mistakes: the note had stopped at the hold point.
- **Synthetic perfect take:** every technique passes at every strictness, except held notes inside chords (about 85 %).

## Tests

`NoteVerifierTests`, `TechniqueTests`, `PluckAnalyzerTests` (Analysis); `DetectionPlanTests`, `ChartDataTests`, bend labels (Views); guitar profile round trip (App settings); XML chart folder audio (Songs).

## Verified

By the user, 2026-11-17: live feedback in the Play tab, guitar calibration, and a full technique-tour take.

## Open (later)

- **String ID** as the strict option (S4: 87.7 %). This was stage 5, deferred.
- **Holds of chord notes** accept about 80 %. A longer window made them worse. Needs more takes, including deliberately wrong ones (cut short, half bends, no slide).
- **Hold thresholds** are still provisional.
- **Lenient on chords** lets about half of ±1 notes through in power chords, where a wrong note can hide in another string's partials.
- **Hit/miss visuals** need a design pass (M10).
