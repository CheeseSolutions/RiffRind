# S3: NAM WaveNet and cabinet convolution in C#

**Question:**
1. Can NAM WaveNet "standard" models run in C# with Vector256 at 48 kHz / 64 frames, using ≤ 15 % of one core?
2. Is FFT convolution with a 64-sample head fast enough for cabinet IRs?

**Answer:** yes to both, so we **port to C#**:
- **NAM standard** costs **6.1 % of one core** in the shipping configuration (NativeAOT). The output matches NeuralAmpModelerCore to **−118 dB** error energy.
- **A 200 ms cab IR** costs **0.28 %** with zero added latency.

**Condition:** the NativeAOT engine must be compiled for **x86-64-v3** (AVX2 + FMA). With NativeAOT's default target, Vector256 isn't hardware-accelerated and the same model needs **368 %** of a core. Decision: [ADR 0006](../adr/0006-engine-isa-x86-64-v3.md).

## Setup

- **Machine:** Ryzen 9 5900X, Fedora 44, .NET 10, ILCompiler 10.0.15. The benchmarks are single-threaded and use Stopwatch. Each figure is the median of 15 runs over 2 s of audio, after 3 warm-up runs.
- **Reference:** [NeuralAmpModelerCore](https://github.com/sdatkinson/NeuralAmpModelerCore) (MIT), current `main`, built Release with `-march=native`. Its `tools/render` and `tools/benchmodel_bufsize` produced the reference output and the native timings. Only the repo's example models were used.
- **Model:** `example_models/wavenet_a1_standard.nam`. This is the A1 "standard" WaveNet, the architecture of most TONE3000 captures:
  - two layer arrays, 16 and 8 channels, kernel 3;
  - dilations 1…512 in each array;
  - tanh activation, not gated;
  - 13,802 weights and a receptive field of 4093 samples.
- **Code:**
  - `src/RiffRind.Dsp/Nam/` holds the .nam loader and the `WaveNet` runtime;
  - `src/RiffRind.Dsp/Convolver.cs`;
  - `tools/RiffRind.Bench` is the benchmark;
  - `tests/RiffRind.Dsp.Tests/NamTests.cs` and `ConvolverTests.cs` hold the tests, with fixtures and attribution in `Fixtures/nam/`.

## Implementation (what makes it fast)

- **Frame-major data with channels padded to a multiple of 8.** A frame of 16 channels is two AVX registers. Padded rows have zero weights, so they stay zero.
- **Layer-major block processing.** Each layer runs over the whole block before the next one starts, so its 3 KB of weights stay in L1.
- **Matrix–vector products as column FMAs.** Each input channel is broadcast and FMA'd against its weight column into the accumulators. Up to 4 accumulators (32 channels) are explicit locals, so the JIT keeps them in registers.
- **Vectorized tanh.** It uses Eigen's [9/8] rational minimax approximation. Its maximum error against exact tanh is 2.3·10⁻⁷.
- **Linear history buffers that rewind instead of wrapping.** When a buffer is full, each layer copies only its own lookback to the front, so there's no modulo per sample.
- **Native memory, allocated up front.** `Process` doesn't allocate (tested).
- **Prewarm on reset.** The model runs on silence for its receptive field, as NAM does, so the output starts from the model's resting point (a DC offset of −0.0012 for this model).

## Results

### Accuracy against NeuralAmpModelerCore

The input is 2 s of synthetic plucked strings, from −26 dBFS up to 0.95 peak, plus a noise burst.

| Model | Block | Max abs error | Error energy re signal |
|---|---|---|---|
| A1 standard | 1, 64, 200 (identical output) | 1.2·10⁻⁵ (output peak 0.44) | **−118.4 dB** |
| Tiny test WaveNet | 64 | 1.1·10⁻⁷ | −133.6 dB |

The outputs aren't bit-exact. They can't be across implementations: the summation order differs, NAM uses scalar `std::tanh` where we use a rational approximation, and the error accumulates over 20 layers. −118 dB is far below audibility and below 24-bit converters.

### CPU, NAM A1 standard (% of one core in real time; 64 frames = a 1333 µs period)

| Build | 64 frames | 128 frames | Per 64-frame block | Worst block |
|---|---|---|---|---|
| NeuralAmpModelerCore, native, fast tanh (the NAM plugin's mode) | 3.1 % | 3.1 % | — | — |
| NeuralAmpModelerCore, native, exact `std::tanh` | 7.3 % | 7.1 % | — | — |
| **C#, JIT** (tiered, PGO) | 6.0 % | 6.1 % | 79.5 µs | 1003 µs (tiering) |
| **C#, NativeAOT, default ISA** | **368 %** | 359 % | 4907 µs | — |
| **C#, NativeAOT, `x86-64-v3`** | **6.1 %** | 6.1 % | **82 µs** | 276–614 µs |
| C#, NativeAOT, `x86-64-v3`, frames per width (2026-11-27) | **4.4 %** | — | **59 µs** | 605–786 µs |

- The C# port is a little faster than native NAM with exact tanh, and about 2× native NAM's fast-tanh mode.
- 2026-11-27: the layer loop is generic over a frame type per padded width (`Dsp.Simd`, `IFrame`), so the JIT/ILC compiles one loop per width with no branches over the vector count: 167 → 110 µs per 128-frame block for A1 standard (AOT), 267 → 151 µs for a TONE3000 capture. `rrbench layers` compared the alternatives on one layer array: Vector128 is 2.3× slower at 16 channels, TensorPrimitives per operation 4×, Vector256 with `TensorPrimitives.Tanh` 1.4×.
- There is headroom for the remaining optimizations: a cheaper activation, fusing the 1×1 into the next layer's work, and multiple frames per weight load.
- At 6 %, an amp is about 1/16 of one core, so several inputs (players) each with an amp fit easily.

### Cabinet convolution (uniformly partitioned overlap-save, NativeAOT `x86-64-v3`)

| IR length | Partition 64 | Partition 32 | Partition 16 |
|---|---|---|---|
| 100 ms (4800 taps) | 0.19 % (2.6 µs/block) | 0.30 % | 0.63 % |
| 200 ms (9600 taps) | **0.28 %** (3.8 µs/block) | 0.50 % | 1.16 % |
| 500 ms (24000 taps) | 0.60 % (8.0 µs/block) | 1.22 % | 2.77 % |

- **Latency.** The output of a block depends on that block's input, so there's no added latency.
- **Accuracy.** Against direct convolution the error is −128 to −136 dB.
- **Block sizes.** The partition size must divide the host block. M5 picks the largest power of two ≤ 64 that divides it (for example 16 for WASAPI's 144-frame periods). Even then the cost stays small.

## Consequences for M5

- **Port, don't bind.** No C++ toolchain is needed in the build, there's no extra native library per platform, and the cost is the same.
- **CPU baseline.** The engine needs x86-64-v3 (ADR 0006). Arm64 (the macOS stub) will need a Vector128 path, because Vector256 isn't accelerated there.
- **Scope of model support.** The loader runs A1 WaveNet: tanh, ReLU, Hardtanh or Sigmoid; not gated; mono. It rejects these with a clear message:
  - LSTM, gated layers, A2 features (condition DSP, FiLM, bottleneck, grouped convolutions, post-stack head), and slimmable containers.

  A1 covers almost all TONE3000 captures. The others can follow when a user needs them.
- **Sample rate.** Models are trained at a fixed rate, almost always 48 kHz. M5 has to resample when the device runs at another rate.
- **Levels.** NAM metadata (`loudness`, `input_level_dbu`, `output_level_dbu`) is parsed. M5 uses it for input calibration and output normalization, as the NAM plugin does.
