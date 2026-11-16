# S4: Score-informed note detection

**Question:** we always know what the player should play. Can a mono DI signal verify that, note by note, well enough for a game?

**Exit criterion (PLAN §7):** ≥ 95 % single-note and ≥ 85 % chord verification on GuitarSet. String ID accuracy is measured for information.

**Answer: yes for pitch, with work left on telling a fresh strike from a ringing note.** At the balanced setting, verification is 96.3 % for single notes and 93.5 % for chord notes on players the thresholds never saw. String ID reaches 87.7 % with per-player calibration.

## Setup

- **Data:** GuitarSet (Xi et al. 2018, CC BY 4.0, Zenodo 3371780).
  - 360 takes of about 30 s, 6 players, comp (chords) and solo, annotated per string;
  - the **mono pickup mix** (`audio_mono-pickup_mix`, 44.1 kHz), the closest thing to our DI signal;
  - not in the repo: `spikes/S4.Detection` reads it from `~/.cache/fretbuzz/datasets/guitarset`.
- **Tool:** `spikes/S4.Detection` (`dotnet run -c Release -- <root>`), about 50 s for 321,236 checks on the 5900X.
- **Fair test:** thresholds are tuned on players 00–02 and reported on players 03–05.

### What is checked

Each annotated note (notes within 60 ms form a group: a strum spreads its strings) is checked as:

| check | should be | what it tests |
|---|---|---|
| the note as written | accepted | hit rate |
| the same audio, pitch moved ±1 semitone | rejected | a wrong fret |
| moved ±2 semitones | rejected | a wrong fret / string |
| 250 ms later, with nothing annotated near (often still ringing) | rejected | a note that wasn't struck again |

"Balanced" is the mean of the four rates, weighted equally.

## Method

The decision for each expected note uses only a window that ends about 60 ms after the onset: 46 ms starting 15 ms after the group's last string. That matches the plan's detection budget.

1. **Pitch: harmonic salience from true spectral peaks.**
   - Each of the first 12 partials (with a little inharmonicity) must be a real local maximum whose *interpolated* frequency is within ±50 cents of the expected note. Its strength is log-compressed against the spectrum's median floor and weighted 1/√h.
   - Partials that another expected note in the chord shares are skipped (score-informed).
   - The note is accepted if its salience reaches a minimum and beats every unexpected neighbour pitch (±1 and ±2 semitones) by a margin.
2. **Struck now:** any of:
   - a spectral-flux onset near the expected time;
   - the pitch's salience rising from just before;
   - a jump in *this note's* partial energy over 3 ms frames, the "strike".

Two things that did not work:

| | single notes balanced | chord notes balanced |
|---|---|---|
| strongest bin in a band per partial (first try) | 87 % | 77 % |
| true peaks at interpolated positions | 95.5 % | 92.4 % |

The first try failed because a 46 ms window smears a low E's lower partials over several semitones, so a wrong neighbour "had" the note's energy. With true peaks, the share of rejections caused by a too-strong neighbour fell from about 90 % to about 50–70 %. The MPM pitch tracker (the tuner's) on the same short windows hits only 70.5 % of single notes: too few periods of a low note in 46 ms.

## Results (players 03–05)

Balanced setting, each group tuned on players 00–02:

| | notes | hit | rejects ±1 | rejects ±2 | rejects not struck | **balanced** | criterion |
|---|---|---|---|---|---|---|---|
| single notes | 10,252 | 89.6 % | 98.8 % | 99.6 % | 97.2 % | **96.3 %** | ≥ 95 % ✓ |
| — solo takes | 6,998 | 93.8 % | 98.7 % | 99.7 % | 97.6 % | 97.5 % | |
| — comp takes | 3,254 | 80.6 % | 99.0 % | 99.4 % | 94.2 % | 93.3 % | |
| chord notes (3+) | 14,531 | 84.0 % | 97.6 % | 97.8 % | 94.5 % | **93.5 %** | ≥ 85 % ✓ |
| dyads | 3,440 | 81.1 % | 98.1 % | 98.4 % | 94.9 % | 93.1 % | |

Whole chords (4,052): all notes verified 65.4 %, all but one note verified **86.9 %**.

**Operating points.** The balanced setting misses about 1 true note in 10, which is too strict for a game. These are the rates when the thresholds are tuned for a minimum hit rate:

| | hit | rejects ±1 | rejects ±2 | rejects not struck |
|---|---|---|---|---|
| single notes, hit ≥ 95 % | 95.2 % | 94.4 % | 94.3 % | 74.8 % |
| single notes, hit ≥ 97 % | 97.5 % | 91.9 % | 91.3 % | 20.3 % |
| chord notes, hit ≥ 95 % | 95.8 % | 85.7 % | 84.6 % | 48.0 % |
| chord notes, hit ≥ 97 % | 98.1 % | 71.0 % | 72.3 % | 38.9 % |

**String ID** (single notes playable on 2+ strings, 20,249 notes). Each note's partial-amplitude profile (partials 1–10, dB relative to the strongest) is compared with the same player's notes from *other* takes, using the 5 nearest neighbours among the strings that can play the pitch:

| method | correct |
|---|---|
| per-player calibration | **87.7 %** |
| most common string for the pitch | 64.9 % |
| lowest fret | 36.8 % |

## Findings

- **Pitch verification is solid,** even at high hit rates: a wrong fret is rejected about 92–94 % of the time with 95–97 % of true single notes accepted. In chords it is weaker (about 85 % at a 95 % hit rate) because partials crowd each other.
- **The weak point is "struck again or still ringing".**
  - At high hit rates, ringing notes pass: 20–75 % rejection.
  - The global flux onset misses 10–30 % of attacks, most in comp takes: fingerpicked and quiet notes inside ringing chords.
  - The note-specific strike detector raised single-note rejection at a 95 % hit rate from 51 % to 75 %, but did not help chords.
- **Timing:** GuitarSet's annotated onsets sit about 5–14 ms after the detected attacks (median), with p10–p90 of roughly −21…+7 ms. The verification window tolerates this.
- **Annotation limits:** GuitarSet notes come from a hexaphonic pickup and pitch tracking. Some "true notes" are bleed or ghost notes the mono mix barely contains. The 1–2 % of notes with no onset, no rise and almost no peaks are likely such notes, so the hit rate here is a lower bound.
- **Cost:** a check is one 8192-point FFT per group plus, for the strike, about 40 short FFTs. In real time the short-frame STFT is computed once per hop for all notes, so the cost is small. The analysis thread has room.

## For M9

- **Detector:**
  - harmonic salience from interpolated peaks, score-informed (skip shared partials, compare unexpected neighbours);
  - decision about 60 ms after the onset, on the analysis thread fed by the input tap;
  - timing from M8's tap timestamps (ABI v8) and A/V offsets.
- **Strictness levels** instead of one threshold, chosen per player:
  - *lenient* (default): hit ≥ 97 %, a wrong fret is still mostly caught, re-strikes are not checked;
  - *normal*: hit ≈ 95 %;
  - *strict*: the balanced setting, plus string ID.
- **Work items, from these numbers:**
  - re-strike detection: per-string transient features, pick-attack noise, energy decay vs. jump; and the player's own calibration;
  - chords judged as "all but one" (86.9 % at balanced);
  - the calibration flow (open strings and a few fretted notes), which also feeds string ID: 87.7 % is good enough to offer as an option;
  - techniques (bends, slides, mutes, harmonics, palm mute) were not tested here. GuitarSet barely annotates them, so they need our own recordings: record DI while playing a chart (M5b + M8) and use the chart as ground truth.
