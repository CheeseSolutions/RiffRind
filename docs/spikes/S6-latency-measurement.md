# S6 — Latency measurement without a loopback cable

**Status:** tools done and validated on synthetic data. The software method has numbers. **The acoustic measurements need a session with the user** (hardware, plus a speaker in front of the mic). The procedure is below.

Code: `spikes/S6.Latency` (`report`, `analyze`, `synth`, `selftest`) and `spikes/S2.Backends --loopback`.

## Method (b): software report

`S6.Latency report [--in SUBSTR] [--out SUBSTR]` reads `pw-dump` and `pw-top`. For the chosen source and sink it prints PipeWire's `Latency` param (quanta + frames + ns) and the live graph quantum, and adds up the capture and playback sides. The JACK probe prints `jack_port_get_latency_range` for comparison.

Measured on the ATR2100x (USB, same device in and out), PipeWire 1.6.10:

| Quantum | Capture | Playback | Software round trip | JACK port latency (cross-check) |
|---|---|---|---|---|
| 128 | 128 + 64 headroom = 192 frames | 128 + 48–64 | 368–384 frames = **7.67–8.00 ms** | 192 + 192 = 8.00 ms |
| 64 | 64 + 48 headroom = 112 frames | 64 + 48 | 224 frames = **4.67 ms** | 112 + 128 = 5.00 ms |

The two sources agree; the difference is the headroom PipeWire chose at that moment. Not included: converter (ADC/DAC) filters, USB transfer, and anything in the output device (a wireless link, DSP in an active speaker).

## Method (a): acoustic differential (guitar → speaker)

One mic hears both the **unamplified pluck** of the strings and, a few ms later, the **amplified sound** from the speaker, on one clock. The gap is guitar → speaker latency. The mic's own latency cancels out. Subtract the air time: ≈ 2.9 ms per metre of (speaker→mic − strings→mic).

`S6.Latency analyze rec.wav --distance-m D` finds onset pairs (quiet onset, then a ≥ 1.5× louder onset 1.5–80 ms later) and reports the median gap.

Self-test on synthetic recordings (30 events each, ±0.2 ms jitter, noise floor −66 dBFS):

| True gap (ms) | 3.00 | 5.33 | 7.50 | 12.00 | 25.00 | 45.00 |
|---|---|---|---|---|---|---|
| Detected | 30/30 | 30/30 | 30/30 | 30/30 | 30/30 | 30/30 |
| Median (ms) | 2.96 | 5.38 | 7.56 | 11.98 | 24.92 | 45.02 |

Real recordings are messier (string squeak, room reflections, the speaker's own onset shape). The first real session will show whether the heuristic needs tuning.

## Method (a′): automatic click loopback (speaker → mic)

`S2.Backends --backend pipewire --frames 64 --loopback --in '<mic>' --out '<speaker>'` plays a 2 ms, 2 kHz Hann-windowed burst every ~0.5 s and times its return into the **same duplex callback**. The result is the true round trip for *that* mic + output pair, including converters, plus air time. It's fully automatic, but it includes the mic's input latency, so it measures the mic path, not the guitar path. It is the best way to measure the **hidden converter latency** that method (b) can't see.

Validated silently through a temporary PipeWire null sink (probe out → null sink → its monitor → probe in), on both the JACK and the `pw_filter` backends: **134 frames (2.79 ms), zero variance, 0 misses**. That's 128 frames for one graph cycle plus a fixed **6-frame detector bias** (the Hann-windowed burst takes 6 samples to cross the threshold at full level). Acoustic results will carry a similar sub-0.2 ms bias that depends on level.

## Validation plan (replaces "the two methods agree within ~2 ms")

Method (b) can't see converter and device latency, so (a) and (b) won't be equal. What has to hold is:

1. **Δ test:** switching the quantum 128 → 64 must lower the acoustic result by exactly the software delta (≈ 2 × 64 frames + headroom change ≈ 3.0–3.3 ms), within ±1 ms. This validates both methods against each other without a loopback cable.
2. **Hidden latency is stable:** (a) − (b) at 64 and at 128 must agree within ±1 ms. That difference is the device/converter contribution, which we report separately.

## Session procedure (with the user)

1. **ATR self-loop (calibrates the hidden converter latency):** headphones in the ATR2100x's jack, one earcup held against the mic grille.
   `S2.Backends --backend pipewire --frames 64 --loopback --duration 30 --click 0.1`, then the same with `--frames 128`.
2. **Guitar path, wired output:** Real Tone Cable plugged in, a wired speaker or headphones as output, the ATR mic about 5 cm from the strings and at a measured distance from the speaker.
   - Terminal 1: `S2.Backends --backend pipewire --frames 64 --in 'Rocksmith.*capture' --out '<speaker>' --duration 120`
   - Terminal 2: `pw-record --target alsa_input.usb-Audio_Technica_Corp_ATR2100x-USB_Microphone-00.analog-stereo --channels 1 --rate 48000 guitar-64.wav`
   - Pluck single notes about 1 s apart, 20 times, hard picking. Repeat at `--frames 128`.
   - `S6.Latency analyze guitar-64.wav --distance-m <d>`
3. **The user's own speaker (radio link):** repeat step 2 with that output. The difference from step 2 is that speaker's own latency, which gameplay compensates for (not part of the 10 ms budget).

## Expected numbers

At 64 frames: software 4.67 ms + Real Tone Cable ADC/USB (≈ 1–1.5 ms) + output DAC (≈ 0.5–1.5 ms) ≈ **6–8 ms guitar → wired speaker**, inside the ≤ 10 ms target. At 128 frames it's about 3 ms more.
