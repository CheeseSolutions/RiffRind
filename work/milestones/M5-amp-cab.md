# M5: amp and cab

**Status:** verified by the user on 2026-11-16 with TONE3000 A2 captures (Marshall) and TF MARSH 4x12 IRs: "never heard such good amp sounds IRL". Merged into `main`.

Branch `m5-amp-cab`. It builds on S3 ([spike](../../docs/spikes/S3-nam-cpu.md), [ADR 0006](../../docs/adr/0006-engine-isa-x86-64-v3.md)).

## What's there

- **Amp (NAM) block.** It loads a `.nam` capture and runs it with our C# WaveNet, which matches NeuralAmpModelerCore to below −118 dB error energy.
  - **A1** (.nam 0.5): the older standard captures.
  - **A2** (.nam 0.6+): per-layer kernel sizes and activations (LeakyReLU), a 16-tap causal head convolution, and an optional layer 1×1.
  - **SlimmableContainer**: TONE3000's current downloads. One file holds the same capture at several sizes (3 and 8 channels); we use the full size, as NAM does by default. Metadata such as loudness comes from the container.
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

  Load errors come back from `rr_chain_set` and show in the Pedalboard tab, for example `amp: lstm.nam: NAM architecture "LSTM" is not supported yet`.
- **Pedalboard UI:**
  - a **Model / IR picker** that lists the library folders `~/.local/share/CheeseHub/RiffRind/models` (.nam) and `~/.local/share/CheeseHub/RiffRind/irs` (.wav), recursively;
  - an **Open folder** button, and a path field for files elsewhere;
  - a **DSP load meter** showing callback p99 as a share of the cycle, plus the peak;
  - a warning when the device doesn't run at 48 kHz while an amp is in the chain;
  - an "Amp + cab" factory template. Files aren't shipped, because TONE3000 captures carry their own licenses.
- **Engine.** It is published for x86-64-v3 (ADR 0006). On CPUs without AVX2/FMA, the app falls back to the in-process engine and says why.

## Measured

**Tests:** 292 in total, 153 of them in `RiffRind.Dsp.Tests`.
- **Amp:** its output equals the bare model; a live model swap doesn't click or allocate; bad files give clear errors.
- **Cab:** its output equals direct convolution with zero latency at blocks of 64, 48 and 40 frames, and exactly 8 frames of delay at 37.
- **WAV reader:** all supported formats.
- **Resampler:** 1 kHz stays at 0.5 amplitude when converting 44.1 → 48 kHz.

**A2** was added after the first user test, when every TONE3000 download failed with "SlimmableContainer isn't supported":
- `A2.nam`, NAM's MIT example, is a test fixture: −121 dB error energy against the reference at blocks of 1, 64 and 200 frames.
- One of the user's own captures (Marshall JVM 01) measured −119 dB against the reference. Captures aren't committed because of their licenses; set `RIFFRIND_NAM_REF_DIR` to compare your own.
- **CPU** (NativeAOT x86-64-v3, 64 frames): A2 full size uses 10.2 % of one core, A1 standard 6.4 %. Since the per-width frames (2026-11-27, `docs/spikes/S3-nam-cpu.md`): A2 6.0 %, A1 standard 4.4 %.

**Live:** PipeWire, Rocksmith cable, 128 frames, chain gate → NAM A1 standard → cab (200 ms) → reverb.

| Callback p99 | Callback max | Glitches | GC | Allocations |
|---|---|---|---|---|
| 280–290 µs (≈ 11 % of 2667 µs) | 431 µs | 0 | 0 | 0 |

The same chain with an A2 capture (Marshall JVM 01) and a TF MARSH 4x12 IR: callback p99 450–465 µs (≈ 17 %), max 736 µs, 0 glitches, 0 GC, 0 allocations.

## Known limits

- **Models only run at 48 kHz.** If the device runs at another rate, the amp still runs and the app warns. Resampling around the model is to do.
- **IRs are resampled when loaded,** to the engine's rate at that time, or 48 kHz if the engine is stopped. The chain isn't rebuilt after a later rate change.
- **Model scope:** WaveNet A1 and A2 only. LSTM, gated or blended layers, FiLM, grouped convolutions, bottlenecks, head1x1, condition DSPs and slimmable layers are rejected with a message. A container always uses its full-size model; a size knob could come later.
- **Input calibration** (`input_level_dbu`) isn't used yet. The Rocksmith cable's level in dBu is unknown, so use the Input knob.

## How to verify (user)

1. Download one or more **standard** WaveNet captures from TONE3000 into `~/.local/share/CheeseHub/RiffRind/models/`, and one or more cab IRs (`.wav`) into `~/.local/share/CheeseHub/RiffRind/irs/`. The Open folder buttons create the folders.
2. Run `scripts/publish-engine.sh` and start the app. On the Pedalboard tab, load the **Amp + cab** template and pick a model and an IR. Play.
3. Switch models and IRs while playing: you should hear a short dip and no click. Check the DSP meter.
4. **Compare with NAM.** Tell me which capture you use. Then, ideally, record a short DI clip with the probe's `--record`. I'll render it through NeuralAmpModelerCore's reference `render` tool and through our amp block, and compare the two numerically. You can also compare by ear against the NAM plugin, if you have it.
