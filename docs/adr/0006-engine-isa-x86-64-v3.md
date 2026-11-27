# ADR 0006: the NativeAOT engine targets x86-64-v3 (AVX2 + FMA)

- Status: accepted (S3, 2026-11-16)
- Evidence: [S3](../spikes/S3-nam-cpu.md)

## Context

NativeAOT compiles for a fixed instruction set. Its default x64 target has no AVX2, so `Vector256` isn't hardware-accelerated and the code falls back to software emulation. The NAM amp model (S3) then needs **368 %** of one core. With `IlcInstructionSet=x86-64-v3` it needs **6.1 %**, the same as under JIT. The JIT detects the CPU at run time, so it has no such problem.

x86-64-v3 means AVX, AVX2, FMA, BMI1/2 and MOVBE. Every x64 CPU has it since Intel Haswell (2013) and AMD Excavator/Zen (2015/2017). Steam's hardware survey has put AVX2 above 95 % for years.

## Decision

- **The x64 engine library is published with `IlcInstructionSet=x86-64-v3`.** DSP code is written with `Vector256` and FMA. For NAM the width is in one place, `Fretbuzz.Dsp.Simd` (`IFrame` and a frame type per padded width; amended 2026-11-27): `WaveNet` holds only NAM's logic, and an ARM64 (NEON) path would be a second set of frames there.
- **Before loading the native engine, the app checks for AVX2 + FMA.** On an older CPU it falls back to the in-process (JIT) engine and says why. That engine runs everywhere, at the cost of sharing the app's GC (ADR 0001).
- **Arm64** (macOS, later) gets `Vector128` code paths when that platform is real. For now, macOS is a stub.

## Consequences

- No CPU dispatch is needed inside the engine, and the code stays simple.
- Pre-2013 Intel and pre-2015 AMD CPUs get the fallback engine: it works, but with more glitch risk under load. That's acceptable for a game whose other requirements are higher anyway.
- The rule for DSP code is that a hot loop must be checked under the shipping NativeAOT configuration, not only under JIT. `tools/Fretbuzz.Bench` with `-p:BenchAot=true` does that.
