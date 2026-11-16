# M4: effects framework

Branch `m4-effects`. Engine ABI v4.

## What's there

- **`Fretbuzz.Dsp`**: a new library (AOT-compatible, no dependencies) with the effect base, DSP primitives and 13 built-in effects.
- **One serial chain per input**: inputs × gain → chain → stereo mix → master volume/mute.
  - A chain is mono until the first block that `MakesStereo` (chorus, flanger, delay, reverb); after that, every block gets L/R.
  - A mono chain is copied to both outputs.
- **Pedalboard tab** in the app:
  - add (grouped by category), remove, reorder, bypass and edit each block (log sliders, choice combos, toggles);
  - an input selector when there are several inputs;
  - factory presets (Clean, Crunch, Lead, Fuzz, Ambient) and user presets, one JSON file each in `~/.config/fretbuzz/presets/`;
  - each input's chain is saved in `settings.json`.
- **Probe**:
  - `--chain all|<file>|<json>` installs a chain;
  - `--swap` rebuilds the chain 20 times per second as a stress test.

## How it works (ADR 0005)

- **Chain spec.** A `ChainSpec` is JSON: blocks with `Id`, `Type`, `Enabled` and `Params` by id.
  - `fb_chain_set(input, json, len)` builds a new immutable `Chain` on the control thread and publishes it with one reference write.
  - Blocks whose id and type are unchanged keep their instance, so a delay or reverb tail survives edits and preset changes.
  - Replaced instances are disposed only after the callback generation has advanced. Their delay memory is native, so it is freed then.
- **Knobs** use `fb_block_param(input, block, param, value)`.
  - The write is lock free (a volatile target) and the chain is not rebuilt.
  - Continuous parameters ramp linearly per sample, 20 ms by default. Reverb size ramps over 1 s.
  - Delay time crossfades between two read heads over 40 ms, so there is no click and no pitch sweep.
- **Bypass** (`fb_block_enable`) is a 10 ms crossfade to dry.
- **Discrete parameters** (phaser stages, ping-pong, wah mode, taper) dip to dry, switch, and come back.
- Effects process in sub-blocks of 32 frames for coefficient updates. The EQ updates its coefficients every 8 samples while a gain or frequency is ramping.
- **Drive** (overdrive, distortion, fuzz) runs its shaper 4× oversampled. The oversampler is two polyphase IIR halfband stages, designed in code and checked by tests:
  - images ≤ −107 dB, passband flat to 0.001 dB;
  - aliasing at 40 dB of drive: overdrive −141 dB, distortion −123 dB, fuzz −90 dB.
- Delay lines are allocated for 192 kHz and use the power-of-two length the current rate needs.
- Denormals are flushed by hand in every feedback path.

## Measured

**Tests:** 258 in total, 119 of them in `Fretbuzz.Dsp.Tests`.

Every effect, every parameter:
- no allocation while processing, ramping or bypassing;
- finite output after loud noise;
- **no clicks**: jumping any continuous parameter from min to max, toggling bypass or switching a discrete parameter never produces a sample step larger than 1.25 × the steady state's own largest step.

Effect behaviour:

| Effect | Check | Measured |
|---|---|---|
| EQ | Band gains | Within ±0.2 dB of the setting |
| Compressor | −10 dBFS sine, threshold −20, ratio 4:1 | −7.1 dB gain change (static curve says 7.5 dB) |
| Gate | Closed | Below −80 dB, or exactly its range setting |
| Wah | Pedal sweep | Peak moves ≥12 dB between heel and toe |
| Delay | 250 ms, 50 % feedback | Echoes exact to the sample, repeat ratio 0.51 |
| Reverb | RT60 at settings of 1 s and 3 s | 1.10 s and 2.70 s, L≠R |
| Overdrive | THD, 6 dB → 40 dB of drive | 0 % → 31 % |
| Distortion | THD, 6 dB → 40 dB of drive | 2.8 % → 42 % |
| Fuzz | THD, 6 dB → 40 dB of drive | 13.7 % → 43 % |
| Chorus | Level swing at 1 kHz | 4.1 dB |
| Flanger | Level swing at 1 kHz | 8.1 dB |
| Phaser | Level swing at 1 kHz | 16.7 dB |

**Live, native engine:** PipeWire, Rocksmith cable, 64 frames at 48 kHz (a 1333 µs cycle).

| Chain | Callback p99 | Callback max | Glitches | GC | Allocations |
|---|---|---|---|---|---|
| Empty | 5 µs | 18 µs | 0 | 0 | 0 |
| All 13 effects in series | 80–95 µs (≈ 7 % of the cycle) | 386 µs | 0 | 0 | 0 |
| `--swap`: 400 rebuilds in 20 s | 70 µs | 269 µs | 0 | 0 engine GCs | 0 |

- Software round trip is unchanged at 4.67 ms. The effects add no buffering.

## Known limits

- **Engine GC.** Rebuilding a chain allocates a few small managed objects inside the engine runtime. No engine GC occurred in the stress test, but a gen0 collection is possible after very many preset switches. The health line shows `engine GCs`, so it would be visible.
- **Effects are a first cut**, tuned by ear only through tests. They are not modelled on specific circuits. Amps and cabs are M5.
- **Effect order is serial.** There are no parallel paths yet; the chain model allows them later.

## Found during verification

- **Gate presets chattered.** The Crunch and Lead presets had the gate at −65/−60 dB, inside the Rocksmith cable's noise:
  - 5 ms RMS of the noise is −66 to −54 dBFS, and the peaks reach about −50 dBFS;
  - the gate flipped open and shut between notes, 20 gain jumps of more than 12 dB in 15 s;
  - the overdrive after it amplified each flip, which sounded like random clicks.

  Fixed: the presets now use −48 dB and the gate's default is −50 dB.
- **Faint, rare crackles on HDMI output, also present in M3 (not M4).** The evidence so far:
  - the engine's chain output, recorded through a tap, is clean;
  - PipeWire's monitor of the HDMI sink is clean;
  - the engine reports 0 glitches.

  In this setup the Rocksmith capture drives the PipeWire graph and the HDMI sink follows on its own clock. PipeWire's error counters rose on both nodes (`pw-top`, ERR column). Open: compare with another output device and 128 frames, and consider making the output the graph driver. LocalFM (1440-frame buffers) was playing into the same graph; retest without it first (see PLAN §9c).

## How to verify (user)

1. Run `scripts/publish-engine.sh`, then the app. Open the **Pedalboard** tab.
2. Load **Crunch** and play. Then:
   - move every knob quickly, including the overdrive's drive, the EQ gains and the delay time;
   - toggle bypass on each block;
   - switch the phaser's stages.

   None of this should click.
3. Load **Ambient**, play a chord and switch to **Lead** while it rings. The reverb tail should carry over, because the reverb's id is kept.
4. Save a preset under your own name, restart the app, and load it again. The chain itself is also restored from settings.
5. With several inputs, each one has its own chain.
