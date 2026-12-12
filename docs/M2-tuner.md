# M2 — Tuner

## What's in it

| Part | Where |
|---|---|
| **Input tap**: the engine copies raw input (before gain) into a lock-free ring in native memory (`rr_input_tap`, ABI v2). The host reads it on its own thread, so analysis never touches the audio thread or crosses the GC boundary (ADR 0001 §4) | `src/RiffRind.Audio/NativeFloatRing.cs`, `EngineCore.InputTap` |
| **Pitch detection**: MPM (McLeod) for the coarse pitch every 512 samples (~94 /s), then a precise measurement of the **fundamental** once the note is steady | `src/RiffRind.Analysis/PitchDetector.cs` |
| Tuner loop: hop, steadiness tracking, hold after the note dies | `src/RiffRind.Analysis/TunerAnalyzer.cs` |
| Note math, tuning presets (guitar 6/7/8-string, bass 4/5/6-string), custom tunings as data | `Notes.cs`, `Tuning.cs` |
| Tuner tab: needle (±50 cents, green zone ±1 cent), strobe, string buttons (auto or locked), chromatic mode, reference A 430–450 Hz, mute output while tuning, custom tuning editor | `src/RiffRind.App/TunerPanel.cs` |

## Why two stages

Guitar and bass strings are stiff, so their partials are slightly sharp of exact multiples (inharmonicity). A period-based estimate like MPM averages over all partials and lands **~4.5 cents sharp** of the fundamental on a typical string (B = 1e-4). Tuners tune the fundamental, so once MPM has seen the same note for 16384 samples (0.34 s), the tuner finds the peak of the Blackman-Harris-windowed spectrum near the MPM estimate by golden-section search on the DTFT. The window's −92 dB sidelobes keep the 2nd partial from pulling the peak, down to 25 Hz. If the fundamental is missing (peak at the edge of the ±30 cent search range), the MPM value is used.

## Accuracy (synthetic, `tests/RiffRind.Analysis.Tests`)

Tones at B0 … E6, each 0.137 semitone off the note; error vs. the true first partial:

| Signal | MPM alone | Tuner (refined) |
|---|---|---|
| Pure sine | ≤ 0.02 cents | ≤ 0.001 cents |
| Stiff string, 12 partials, decaying, noise | +3.8 … +4.8 cents | ≤ 0.01 cents |
| Same, fundamental −20 dB (bass through a small pickup) | — | ≤ 0.08 cents |
| Fundamental missing | no octave error | falls back to MPM (±10 cents) |

End to end (test tone → virtual PipeWire source → native engine → input tap → tuner): **−7.21 cents measured, −7.21 true.**

## Verification (by the user)

1. Real Tone Cable in, start the engine on the Audio tab, open the **Tuner** tab. Output is muted while tuning (checkbox).
2. Tune all strings with RiffRind (needle, then strobe for the last fraction of a cent).
3. Cross-check each string with another tuner (clip-on or phone app). Target: within ±1 cent. If they disagree, try plucking softly at the 12th fret position too; clip-ons and apps differ in how they treat the attack and the partials.
4. Try a preset change (e.g. Drop D), the chromatic mode, A4 = 432, and a custom tuning; restart the app and check they're remembered.

## Verified (2026-11-16, by the user)

Tuned with RiffRind and cross-checked by ear and against another tuner: in tune.
