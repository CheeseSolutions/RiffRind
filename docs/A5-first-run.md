# A5: first-run setup

Branch `a5-first-run` (on top of `a4-guitar-nav`), 2026-11-19. Fifth milestone of the app shell (ADR 0012).

## What it does

- **Setup screen**, four steps, each skippable: sound (devices, buffer, audio on, input level, gain, volume) →
  latency (sound test, picture test, check; taps by strumming or with Space) → your guitar (noise floor, each string
  open and at the 5th fret) → songs (folders, add a folder, Rocksmith keys found or where to put them, rescan).
- It opens by itself on a start where no devices are chosen and it was never shown (`MachineSettings.SetupDone`);
  afterwards from Settings → "Run the setup again" or `--screen setup`. Your existing configuration has devices, so
  it won't appear on its own.
- **Calibration without a screen** (AppCore): `LatencyCalibration` and `GuitarCalibrationRun` hold what was inside
  the developer panels; the Calibration tab and the setup both draw them. Results are data (`LatencyResult`,
  `GuitarFeedback`); each screen words them.
- `AudioSection`: the audio rows shared by Settings and the setup.
- While a test or the guitar calibration runs, plucks don't press buttons, and Space/Enter are taps (when tapping
  with the key), not "press the focused button"; Esc stops the test.

## Checked here

- 482 tests, all passing (2 new: the guitar calibration run against a fake engine: noise floor, the pick list, skip,
  save, a noisy input, the engine stopping).
- On an empty configuration the app starts in the setup; screenshots of steps 1 and 4; `SetupDone` is written on
  leaving. The developer tabs and the song list are byte-identical to `main`; the Calibration tab draws as before.
- Debug and Release build with 0 warnings.

Not checked here: any test with audio (clicks, strums, key taps, the falling blocks, picking strings). The
calibration code was moved, not rewritten, but it has not run since.

## To verify

See the combined list in [the shell checklist](shell-checklist.md).
