# S8: notes played into the engine

Status: **measured, nothing heard** (2026-12-01). Code: the engine itself (ABI 12, ADR 0023) and
`tools/RiffRind.Probe run --keys --notes <count>`. Question (PLAN §9b, a keyboard's prerequisite): when a key's
note event is handed to the engine, how long until its sound is in a block, and does it cost the audio thread
anything?

## Verdict

An event sounds from the start of the next block: half a block on average, one block at most. That is below the
latency budget by a wide margin (a guitar's own round trip here is 6.7 ms at 128 frames), and nothing about it
depends on the buffer of a capture device, because there is none. The audio thread neither allocates nor runs late
for it. Scheduling an event inside its block (it carries its time) would take the average to zero and make the
delay constant; it was left out, see "Not done".

## Measured

Fedora, PipeWire, the output of the user's configuration, muted. A generated input (nothing captured), a note
source on it, a tap on the chain output. Each note is sent at a random moment; the delay is from just before the
event is written into the ring to the start (the cycle time) of the block whose samples first differ from zero.
The voice's first sample is zero by construction (its attack ramps from nothing), so "first block" is exact.

| Engine | Buffer | Notes | Min | Median | p95 | Max | A block | Callback p99 | Late | Allocated |
|---|---|---|---|---|---|---|---|---|---|---|
| native | 64 @ 48 kHz | 60 | 0.01 ms | 0.64 ms | 1.24 ms | 1.31 ms | 1.33 ms | 10 µs | 0 | 0 |
| native | 128 @ 48 kHz | 60 | 0.06 ms | 1.46 ms | 2.61 ms | 2.84 ms | 2.67 ms | 10 µs | 0 | 0 |
| in-process | 64 @ 48 kHz | 40 | 0.04 ms | 0.46 ms | 1.17 ms | 5.79 ms | 1.33 ms | 35 µs | 1 | 0 |
| in-process | 128 @ 48 kHz | 40 | 0.00 ms | 1.43 ms | 2.61 ms | 4.43 ms | 2.67 ms | 20 µs | 1 | 0 |
| native, with the Real Tone Cable as a second input | 128 @ 48 kHz | 15 | −0.01 ms | 1.60 ms | 2.37 ms | 2.37 ms | 2.67 ms | 15 µs | 0 | 0 |

- The native engine stays within a block (2.84 ms against 2.67 is a cycle that woke late by scheduling; no callback
  was counted late).
- The in-process engine's outliers (5.8 ms, one late callback each run) are the development engine sharing the
  app's runtime (ADR 0001); the app runs the native one.
- What follows the block is the same for every sound the engine makes: the output's latency (192 frames = 4.0 ms
  reported with the cable in the graph; "0" is what PipeWire reports for the HDMI output alone, not a measurement).
- The engine ran with only a generated input: no capture device is needed to drive it (PipeWire; WASAPI's loop is
  driven by the render stream, see the Wine run in [keyboard.md](../keyboard.md)).

## What was not measured

- **Key to sound, end to end.** The computer keyboard's own delay (its scan rate and USB polling, typically 1 to
  8 ms, and SDL's event queue up to a frame) is in front of the engine and is not the engine's. The app sends a
  computer key's note when the window's event loop sees it, so a key pressed between two frames waits for the next
  one (up to 16.7 ms at 60 Hz, less with vsync off). A MIDI device will deliver events on its own thread, without
  that wait: measure it then, with a loopback as in S6.
- **By ear.** Nobody has listened to it.

## Not done

- Events are not placed inside their block. `NativeNote.TimeNs` is in the ABI for it; with it, the delay would be a
  constant (one block, or a chosen figure) instead of 0 to 1 blocks. At 64 to 128 frames the jitter is ±0.7 to
  ±1.3 ms, under what is audible for single notes; chords struck "together" land in the same block anyway.
