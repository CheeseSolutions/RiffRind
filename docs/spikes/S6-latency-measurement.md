# S6 — Latency measurement without a loopback cable

**Status (2026-11-15 hardware session):** the **measurement principle is validated** on a wired analog path (the click loopback passes both checks below). **The guitar pluck analyzer is not validated:** on HDMI it showed +1.4 ms instead of the expected +3.0 ms going from 64 to 128 frames. We couldn't tell whether HDMI or the analyzer is responsible, and that's left open. See "Results" at the end.

The numbers here describe one example setup (the developer's hardware). They are **not** constants or correction factors for the app. The app reports per-setup latency from the backend, and the part only a person can hear (wireless links, speaker DSP) is handled by per-user calibration in the gameplay milestones.

Code: `tools/spikes/S6.Latency` (`report`, `analyze`, `synth`, `selftest`) and `spikes/S2.Backends --loopback` (S2.Backends was removed in the post-M9 cleanup; the loopback mode is in git history at `6b42e70` and would move to `rrprobe` if needed).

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

## Results — hardware session 2026-11-15

### Click loopback, wired analog: method validated ✅

Onboard analog headphone output (Starship/Matisse HDA) → earcup held on the ATR2100x grille → ATR2100x input. Two devices, two clocks, PipeWire `pw_filter` backend, 30 s per run, click amplitude 0.1.

| | 64 frames | 128 frames | Δ |
|---|---|---|---|
| Software round trip (`S6.Latency report`) | 3.67 ms (ATR capture 112 + analog playback 64 frames) | 6.67 ms (192 + 128) | +3.00 ms |
| Acoustic round trip, median (61 clicks each, 0 misses) | **7.04 ms** (p10 6.65, p90 7.13) | **9.77 ms** (p10 9.35, p90 10.90) | **+2.73 ms** ✅ |
| Hidden part (acoustic − software) | 3.37 ms | 3.10 ms | stable ✅ |

- Δ test: the acoustic change is within 0.3 ms of the software change (criterion ±1 ms).
- Hidden latency: about **3.1–3.4 ms** of ADC + USB + DAC + ~0.1 ms detector bias that PipeWire doesn't report. It's stable across quanta.
- **Consequence for M1:** the expected guitar → wired output latency on this hardware is ≈ 3.7 + 3.3 ≈ **7 ms at 64 frames** (target met) and ≈ 10 ms at 128 frames (at the limit). **Default to 64 frames.**
- 0 xruns in every run.

### Guitar → HDMI monitor speakers: inconclusive ⚠️

Rocksmith Real Tone Cable → `pw_filter` pass-through → HDMI (GA106) → monitor speakers. ATR mic ~50 cm from the strings and ~25 cm from the speaker (air-time correction +0.73 ms). Single plucks about every 1.6 s, 40 s per run.

| | 64 frames | 128 frames | Δ |
|---|---|---|---|
| Software (Rocksmith capture + HDMI playback) | 3.67 ms | 6.67 ms | +3.00 ms |
| Acoustic, all pairs (median, corrected) | 15.44 ms (24 pairs) | 15.75 ms (26 pairs) | +0.3 ms |
| Acoustic, main cluster only (dropping 28 ms echo pairs at 64; 2–5 ms mis-pairings at 128) | 15.06 ms (21) | 16.48 ms (18) | +1.4 ms ❌ |

- The Δ is outside ±1 ms, so this result is **not** used.
- The guitar → HDMI speaker latency is ~15 ms, of which ~11–12 ms is outside RiffRind (cable ADC, GPU HDMI audio, the monitor's audio path). That's typical for HDMI sinks and falls in the "output device latency" that the target excludes.
- Open question, not resolved:
  1. HDMI absorbs part of the buffer change (less likely: the onboard analog sink reports the same 1024-frame ALSA period and behaved correctly), or
  2. the pluck analyzer misreads real recordings. Seen: 9/26 mis-paired events at 128 frames (pick click and note onset taken as two events), a 12.3–15.9 ms spread at 64 frames, and the string sound only 4–10 dB above the room at 50 cm.
- **Next step when it matters** (the gameplay A/V calibration milestone at the latest): the click loopback through the HDMI speakers at 64/128 tells 1 and 2 apart in a minute. If it's 2, rework the analyzer (e.g. pair by cross-correlating the DI signal with the mic recording instead of using onset heuristics).

### Other observations

- The ATR2100x's own headphone jack gave no sound in this session (software confirmed the signal reached the device; the cause is likely the hardware monitor or volume control). It wasn't needed.
- A first, unusable 128-frame guitar recording (typing noise instead of plucks) was discarded. The analyzer reported an implausible 9 ms for it. That's another reason it needs sanity checks (minimum pair count, cluster spread) before it reports a number.
