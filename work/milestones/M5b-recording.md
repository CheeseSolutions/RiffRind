# M5b: recording

**Status:** verified by the user on 2026-11-16: takes record, stop without crashing, and the files sound right. Merged into `main`.

Branch `m5b-recording`. PLAN §9b. The engine side (per-consumer taps, frame-aligned multi-signal taps, drop counter) already exists since M3 (ABI v3).

## What's there

- **Record bar** above the tabs, so it works from any tab:
  - Record/Stop, a blinking REC indicator and a timer;
  - the mode: **DI + processed** (default), **DI only** or **Processed only**;
  - the folder (default `~/Music/RiffRind`, the XDG music folder) and an Open folder button;
  - the last take's file names.

  Recording needs a running engine. A take ends cleanly when the engine stops or restarts, for example after a device or buffer change, and the app says why.
- **Files** per take, named `YYYY-MM-DD HH-MM-SS DI.wav` and `… Processed.wav`. With several inputs the DI files are `DI 1`, `DI 2`, and so on.
  - **DI:** mono, the exact engine input before gain. Playing it back through a chain reproduces the take (re-amping).
  - **Processed:** stereo, the mixed chain output before master volume and mute. Muting the speakers doesn't mute the recording.
  - Format: 32-bit float WAV at the device rate. Every file starts on the same frame and has the same length, so they line up in a DAW.
- **`TakeRecorder`** (`RiffRind.Analysis.Recording`): one engine tap carries every recorded signal, interleaved and written in the same callback.
  - A writer thread (never the audio thread) splits the signals into files.
  - The tap buffers 8 s, so the disk only has to keep up on average.
  - If the writer ever falls 8 s behind, whole frames are dropped from every track alike, so the tracks stay aligned. The drops are counted and shown.
  - The WAV headers are rewritten every second, so a crash leaves playable files.
  - The 4 GiB WAV limit (about 3 hours of DI + processed) ends the take with a message.
- **Probe:** `--record <folder>` writes the same files: DI of every input plus processed.

## Measured

- **Tests** (55 in `RiffRind.Analysis.Tests`):
  - 8 s of numbered frames come out exactly in DI and processed L/R, with nothing lost and nothing shifted;
  - the header is valid while recording;
  - drops are counted;
  - an unwritable folder fails at start.
- **Live:** PipeWire, Rocksmith cable, 128 frames, 5 s takes, 0 dropped.
  - With an empty chain, processed L **equals the DI sample for sample** (max difference 0, lag 0): the tracks are aligned on the real engine.
  - With gate + NAM + cab + reverb, the take records with 0 drops.

## How to verify (user)

1. Start the app (engine running). Leave the mode at **DI + processed** and press **Record**. Play for 20–30 s, then press **Stop**.
2. **Open folder**: there are two files, `… DI.wav` and `… Processed.wav`.
3. Load both into a DAW (Audacity, Reaper, Ardour…) at the start of two tracks. The pick attacks line up exactly, and the processed track sounds like what you heard.

## Known limits

- **The processed track can go above 0 dBFS.** It's taken before the master volume: the user's first take peaked at +8 dBFS. Float WAV keeps the excess without clipping, but a plain media player will distort. Lower the track in a DAW.
  - The user chose to keep this rather than record after the master volume, which would record silence while muted. It's easy to change later, and the DI is always there to process again.

## Later

- **Re-amping:** play a DI file through the current chain instead of the live input. The DI is recorded for exactly this.
- FLAC, takes longer than 4 GiB (RF64), a record hotkey or footswitch, and count-in or punch-in for the game modes.
