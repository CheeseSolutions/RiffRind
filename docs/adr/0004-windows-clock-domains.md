# ADR 0004: Windows audio, with the output as master clock, inputs through our drift compensator, and ASIO on one clock

- Status: **proposed** (pending the user's verification of M3 on Windows)
- Date: 2026-11-16
- Evidence: [M3 notes](../../work/milestones/M3-cross-platform.md) (simulation numbers, Wine run)

## Context

On Windows there is no PipeWire that locks devices together. The usual setup is the Real Tone Cable (its own USB clock) in, and a different device out. Two crystals differ by roughly ±50–300 ppm. Without compensation, the input buffer slowly runs empty or overflows, which shows up as a click every few seconds to minutes. PLAN M3 asks for our own drift-compensating resampler, with no glitches over 1 h.

## Decision

- **WASAPI exclusive, event driven, is the default Windows backend.** The output stream's thread is the master: it pulls every input, runs `EngineCore.Process` and writes the device buffer. Each distinct input device has its own capture thread, so inputs sharing a device share one stream.
- **Inputs go through `DriftCompensator`.** This is an SPSC ring plus a 16-tap Kaiser-windowed sinc with 512 interpolated phases, driven by a PI loop on the buffer fill:
  - The fill is **timestamped**: buffered samples plus the samples accrued since the packet's capture time, using WASAPI's QPC position, clamped to "now".
  - Measured only at pull time, the fill would carry a sawtooth the size of one input period. The loop would turn that into pitch modulation, as the first simulation showed: −23 dB residual and underruns.
  - The loop is gain-scheduled: ω = 2 rad/s while acquiring, settling to 0.25 rad/s, with ζ = 0.9. It uses conditional-integration anti-windup.
  - A backlog of more than a quarter of the target is dropped once, not slewed. That counts as a resync and is reported as a glitch.
  - The target fill is `input period + output block + filter look-ahead + 1 ms`.
- **ASIO runs on the driver's own buffer switch.** One driver means one clock, so no resampling. The driver is created and called on a dedicated STA thread with a message pump. Inputs and output must name the same driver.
- **Shared mode is opt-in** (`EngineFlags.AllowSharedMode`, "Allow shared mode" in the UI). It is never a silent fallback, because the latency difference (≈ +10–20 ms) must be visible as a choice.
- All Windows APIs are hand-written COM vtable calls, so there are no dependencies and the code is NativeAOT-safe. The ASIO interface is declared from its public description, with no Steinberg SDK code.

## Consequences

- Split-device latency on Windows costs one input period plus 1 ms plus 8 samples more than a single device. A same-device check (one interface for in and out) could skip the compensator later.
- The compensator is exercised on Linux by simulation tests:
  - 0 to ±900 ppm drift;
  - input blocks of 32, 64, 128 and 480 frames;
  - 0.5 ms jitter;
  - startup bursts.
  
  The real-device check (1 h, no glitches) needs Windows hardware: the user's step.
- ASIO is a Steinberg trademark. A public build that names it needs Steinberg's free licence agreement. Code-wise we depend on nothing of theirs.
- The macOS backend is a stub (`CoreAudioBackend`, never available). The planned shape is the same as WASAPI's: output as master, compensator for inputs on other clocks.
