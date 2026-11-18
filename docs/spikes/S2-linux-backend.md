# S2 — Linux backend: native PipeWire vs JACK API vs miniaudio

**Decision:** native **PipeWire `pw_filter`** is the primary Linux backend. The **JACK API** is kept as a small fallback. **miniaudio** is not used on the low-latency path. See [ADR 0002](../adr/0002-linux-backend-pipewire.md).

## Setup

- Same machine as S1. ATR2100x capture → probe → ATR2100x headphone out (one clock), muted pass-through, 30 s per run.
- Code (removed after M9, see git history at `6b42e70`): `spikes/S2.Backends` (`--backend jack|pipewire|ma-pulse|ma-alsa|ma-jack`), bindings in `spikes/Spikes.Jack` and `spikes/Spikes.PipeWire`, miniaudio C shim in `spikes/native` (`build.sh` fetches miniaudio 0.11.22, public domain / MIT-0).
- All three call the same allocation-free C# kernel (`ProbeDsp`) through `[UnmanagedCallersOnly]` function pointers.
- Script: `spikes/S2.Backends/scripts/suite.sh`.

## Results

| Backend | Frames | Runs on | xruns | Callback interval p50 / p99.9 / max (µs) | End offset p50 / p99.9 / max (µs) | Reported latency |
|---|---|---|---|---|---|---|
| JACK API (pipewire-jack) | 128 | PipeWire RT data thread | 0 | 2680 / 3010 / 3043 | 30 / 50 / 352 | capture 192 + playback 192 frames = **8.00 ms** |
| PipeWire `pw_filter` | 128 | PipeWire RT data thread | 0 | 2680 / 3020 / 3891 | 40 / 380 / 1041 | same graph: 2 × (128 + 64 headroom) ≈ **7.7–8.0 ms** (S6 report) |
| JACK API (pipewire-jack) | 64 | PipeWire RT data thread | 0 | 1340 / 1670 / 1683 | 20 / 40 / 153 | capture 112 + playback 128 frames = **5.00 ms** |
| PipeWire `pw_filter` | 64 | PipeWire RT data thread | 0 | 1340 / 1640 / 1679 | 20 / 40 / 173 | 2 × (64 + 48 headroom) = **4.67 ms** (S6 report) |
| miniaudio, PulseAudio | 128 | miniaudio thread | 0 | **190 / 10680 / 10714** | – | internal capture 256 × **4**, playback 256 × 1, so ≥ 26 ms |
| miniaudio, PulseAudio | 64 | miniaudio thread | 0 | **10 / 10670 / 10877** | – | internal capture 128 × 4, playback 128 × 1 |
| miniaudio, ALSA (`pipewire` ALSA plugin) | 128 | miniaudio thread | 0 | 2680 / 2970 / 3052 | – | 128 × 2 periods per direction **on top of** the graph |
| miniaudio, JACK | 128 | – | – | – | – | `ma_device_init` failed for duplex (`MA_INVALID_ARGS`), not pursued |

"Reported latency" is software only (buffers in the PipeWire graph). The converter/USB latency comes on top and is measured in S6.

## Analysis

- **JACK API vs native PipeWire: no measurable difference.** Under PipeWire, `libjack.so.0` is a thin layer over the same graph. Both run on PipeWire's RTKit-raised data thread, at the same quantum, with the same latency. Both did 64 frames with no xruns.
- **Why native PipeWire anyway:**
  - It doesn't depend on the pipewire-jack shim being installed and selected. On some distros `libjack` resolves to JACK2 or isn't there.
  - Node properties (`node.latency`, `node.force-quantum`, `node.always-process`, RT process flag) are set directly.
  - The clock block (`spa_io_position.clock`) gives `rate_diff`, `delay`, `next_nsec` and the xrun-recover flag on every cycle. That's useful for drift monitoring and A/V sync later.
  - It can become a driver, and it gives full device/port/link control (in M1 through the registry instead of `pw-link`).
  - The binding is small: about 20 functions and two structs, with offsets checked against the 1.6 headers (`spikes/Spikes.PipeWire/offsets.c`).
- **JACK as a fallback:** about 150 lines, and it covers JACK2 systems (and pipewire-jack where native PipeWire somehow isn't usable). Cheap to keep behind the backend abstraction.
- **miniaudio is out for the amp path.** Through PulseAudio it delivers callbacks in bursts, with 10.7 ms gaps and 4 capture periods. Through the ALSA plugin it adds its own 2-period buffering per direction on top of the graph, on a non-RT thread. It could be a last-resort "works everywhere" fallback, but nothing needs it now.
- **Drift:** with separate input and output devices, PipeWire resamples follower devices adaptively to the driver. Our callback sees one clock, so this needs no code on Linux. **Not yet verified with the Real Tone Cable**, which isn't plugged in. To do in M1: Real Tone Cable → separate output for 1 h, watching `pw-top` ERR / rate and our xrun counter.

## Open (needs hardware / the user)

- Acoustic round trip per backend (`S2.Backends --loopback`) with a speaker in front of the mic. See S6.
- Real Tone Cable + separate output drift run (M1).
- Lower headroom: PipeWire uses `api.alsa.headroom` 48–64 frames on the ATR2100x. A WirePlumber rule could lower it; try it in M1 and measure.
