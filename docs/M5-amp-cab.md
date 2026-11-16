# M5: amp and cab

Branch `m5-amp-cab`. It builds on S3 ([spike](spikes/S3-nam-cpu.md), [ADR 0006](adr/0006-engine-isa-x86-64-v3.md)).

## What's there

- **Amp (NAM) block.** It loads a `.nam` capture and runs it with our C# WaveNet: A1, matching NeuralAmpModelerCore to −118 dB.
  - Params: Input (dB), Output (dB), and Normalize, on by default. Normalize brings the model's reported `loudness` to −18 dB, as the NAM plugin does.
  - The amp is mono. A stereo signal is summed before it, so place stereo effects after the amp.
- **Cabinet (IR) block.** It loads a `.wav` impulse response:
  - formats: PCM 16/24/32, float 32/64, or WAVE_FORMAT_EXTENSIBLE; channels are mixed to mono;
  - the IR is resampled to the device rate with a windowed sinc, cut to 2 s, and normalized to unit energy;
  - params: Level, Low cut, High cut.

  Convolution is uniformly partitioned. The block uses the largest partition of 64/32/16/8 that divides the host block, so it adds no latency. Odd block sizes fall back to an 8-frame FIFO, which adds 0.17 ms.
- **Files in chains.** `BlockSpec.Resource` holds the file path. Files are loaded on the control thread when the chain is built:
  - a new block gets its file before it is published;
  - changing the file of a running block swaps the new one in behind a 5 ms dip to silence, not to dry, so you don't get a burst of clean DI through the amp;
  - the audio thread never frees anything: the replaced model goes to a retired slot and the control thread disposes it.

  Load errors come back from `fb_chain_set` and show in the Pedalboard tab, for example `amp: lstm.nam: NAM architecture "LSTM" is not supported yet`.
- **Pedalboard UI:**
  - a **Model / IR picker** that lists the library folders `~/.config/fretbuzz/models` (.nam) and `~/.config/fretbuzz/irs` (.wav), recursively;
  - an **Open folder** button, and a path field for files elsewhere;
  - a **DSP load meter** showing callback p99 as a share of the cycle, plus the peak;
  - a warning when the device doesn't run at 48 kHz while an amp is in the chain;
  - an "Amp + cab" factory template. Files aren't shipped, because TONE3000 captures carry their own licenses.
- **Engine.** It is published for x86-64-v3 (ADR 0006). On CPUs without AVX2/FMA, the app falls back to the in-process engine and says why.

## Measured

**Tests:** 292 in total, 153 of them in `Fretbuzz.Dsp.Tests`.
- **Amp:** its output equals the bare model; a live model swap doesn't click or allocate; bad files give clear errors.
- **Cab:** its output equals direct convolution with zero latency at blocks of 64, 48 and 40 frames, and exactly 8 frames of delay at 37.
- **WAV reader:** all supported formats.
- **Resampler:** 1 kHz stays at 0.5 amplitude when converting 44.1 → 48 kHz.

**Live:** PipeWire, Rocksmith cable, 128 frames, chain gate → NAM A1 standard → cab (200 ms) → reverb.

| Callback p99 | Callback max | Glitches | GC | Allocations |
|---|---|---|---|---|
| 280–290 µs (≈ 11 % of 2667 µs) | 431 µs | 0 | 0 | 0 |

## Known limits

- **Models only run at 48 kHz.** If the device runs at another rate, the amp still runs and the app warns. Resampling around the model is to do.
- **IRs are resampled when loaded,** to the engine's rate at that time, or 48 kHz if the engine is stopped. The chain isn't rebuilt after a later rate change.
- **Model scope:** A1 WaveNet only. LSTM, gated layers, A2 and slimmable models are rejected with a message. See S3.
- **Input calibration** (`input_level_dbu`) isn't used yet. The Rocksmith cable's level in dBu is unknown, so use the Input knob.

## How to verify (user)

1. Download one or more **standard** WaveNet captures from TONE3000 into `~/.config/fretbuzz/models/`, and one or more cab IRs (`.wav`) into `~/.config/fretbuzz/irs/`. The Open folder buttons create the folders.
2. Run `scripts/publish-engine.sh` and start the app. On the Pedalboard tab, load the **Amp + cab** template and pick a model and an IR. Play.
3. Switch models and IRs while playing: you should hear a short dip and no click. Check the DSP meter.
4. **Compare with NAM.** Tell me which capture you use. Then, ideally, record a short DI clip with the probe's `--record`. I'll render it through NeuralAmpModelerCore's reference `render` tool and through our amp block, and compare the two numerically. You can also compare by ear against the NAM plugin, if you have it.
