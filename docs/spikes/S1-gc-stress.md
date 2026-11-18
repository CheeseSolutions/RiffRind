# S1 — Managed audio callback under GC stress

**Question:** can a C# callback hold 64–128 frame buffers while the rest of the process stresses the GC?
**Answer:** **not if it shares the host's GC (option A)**. An **isolated NativeAOT engine (option B)** holds both 128 and 64 frames with zero xruns under extreme GC stress. Decision: [ADR 0001](../adr/0001-isolated-nativeaot-audio-engine.md).

## Setup

- Ryzen 9 5900X, Fedora 44, kernel 7.2 `PREEMPT_DYNAMIC`, PipeWire 1.6.10 (JACK API via pipewire-jack), .NET 10.0.13 runtime, ILCompiler 10.0.15, workstation concurrent GC.
- Device: ATR2100x USB mic, capture → our client → its own headphone output (one clock). Output muted (gain 0, identical code path).
- Callback: JACK process callback through `[UnmanagedCallersOnly]` + function pointers, no delegates. Pass-through plus **500 biquads/sample** of synthetic DSP. That's ~125 µs per 128-frame callback, about 5 % of the budget, roughly a modest amp + effects chain. **0 bytes allocated in the callback** in every run (measured with `GC.GetAllocatedBytesForCurrentThread`).
- Measured per cycle, against the cycle start reported by `jack_get_cycle_times` (same `CLOCK_MONOTONIC` as `Stopwatch`):
  - **entry delay**: cycle start → our managed code runs. A GC in progress blocks the reverse-P/Invoke transition here.
  - **end offset**: cycle start → callback returns. Above the period means we were late.
  - **xruns**: JACK xrun callback.
- Code (removed after M9, see git history at `6b42e70`): `spikes/S1.Engine` (engine), `spikes/S1.NativeEngine` (the same engine as a NativeAOT `.so`), `spikes/S1.GcStress` (host + stress), scripts in `spikes/S1.GcStress/scripts/`.

Stress profiles (all in the host process, never on the audio thread):

| Profile | What it does |
|---|---|
| `--alloc N` | N threads allocating as fast as possible: small arrays and strings, 0.2 % LOH arrays, with a 50k-object live window. Pathological |
| `--game-alloc R` | One "sloppy game/UI" thread, rate-limited to R MB/s of small objects, 10 % kept alive for about 1 s. Realistic |
| `--heap-mb M` | M MB live object graph (expensive gen2 marking) |
| `--force-gc` | Forced blocking gen0 every 50 ms, gen1 every 500 ms, compacting gen2 every 5 s |
| `--full-stress` | `--alloc 2 --heap-mb 512 --force-gc` |

## Results (60 s per run after a 3 s warm-up, 128 frames = 2.67 ms period unless noted)

| Run | Engine | Stress | Host GCs (0/1/2) | Host GC pause | xruns | End offset p99.9 / max (µs) | Entry delay max (µs) |
|---|---|---|---|---|---|---|---|
| A0 | managed | none | 0/0/0 | 0 ms | **0** | 170 / 214 | 99 |
| G1 | managed | game 10 MB/s | 36/10/4 | 82 ms | **7** | 470 / 5386 | 5267 |
| G2 | managed | game 100 MB/s | 359/99/33 | 699 ms | **40** | 3250 / 6071 | 5958 |
| G3 | managed | game 100 MB/s + 512 MB heap | 326/66/1 | 689 ms | **34** | 3230 / 4992 | 4755 |
| G4 | managed | game 100 MB/s, `SustainedLowLatency`, gen0size 256 MB | 40/40/40 | 1316 ms | **40** | 31800 / 35111 | 34990 |
| A1 | managed | alloc ×1 | 6039/6039/2275 | 30.7 s | **2362** | 17950 / 52926 | 52813 |
| A2 | managed | alloc ×2 + 512 MB heap | 6379/6379/205 | 22.8 s | **1998** | 16100 / 21081 | 20959 |
| A3 | managed | A2 + `SustainedLowLatency` + gen0size 256 MB | 1191/1191/221 | 20.8 s | **1033** | 28120 / 33284 | 33183 |
| A4 | managed | alloc ×1 + `SustainedLowLatency` + gen0size 256 MB | 4874/4874/3917 | 9.2 s | **999** | 12780 / 16890 | 16777 |
| A5 | managed, **64 frames** | alloc ×1 | 7136/7136/2703 | 30.1 s | **4002** | 17420 / 30608 | 30547 |
| B1 | **NativeAOT** | game 100 MB/s + 512 MB heap | 326/66/1 | 743 ms | **0** | 180 / 286 | 145 |
| B2 | **NativeAOT** | full stress | 8218/7911/269 | **22.5 s** | **0** | 240 / 316 | 143 |
| B3 | **NativeAOT**, **64 frames** | full stress | 8200/7878/268 | **22.5 s** | **0** | 150 / 485 | 426 |

Engine-runtime GC count in all B runs: **0** (the isolated runtime never collected).

### 30-minute exit runs (option B, full stress)

| Run | Cycles | Host GCs (0/1/2) | Host GC pause | Late | Lost | JACK xruns | End offset p99.9 / max (µs) | Entry delay max (µs) | Engine GCs |
|---|---|---|---|---|---|---|---|---|---|
| 128 frames, 30 min | 669,407 | 241,239 / 232,580 / 7,833 | **642.6 s (36 %)** | **0** | **0** | 3 | 770 / 1062 | 924 | **0** |
| 64 frames, first 5 min (before the USB disconnect) | 224,979 | 40,317 / 38,843 / 1,318 | 112.0 s (37 %) | **0** | 107 | 3 | 710 / 1289 | 1214 | **0** |
| 64 frames, full 30 min ⚠️ | 1,349,686 | 244,071 / 235,061 / 7,987 | 670.4 s (37 %) | 1 ¹ | 140 | 5 | 450 / 2724 | 2672 | **0** |
| Control: 128 frames, **no stress**, 30 min | 674,934 | 0 / 0 / 0 | 0 | **0** | **0** | **0** | 740 / 1095 | 965 | **0** |

"Lost" = gap between two callbacks above 1.5 periods, i.e. the graph didn't run a cycle at all. Our code can't cause that; it never got called.

¹ After the ATR2100x dropped off the USB bus (see below), so not against the real device.

- **The engine never missed a deadline in 30 minutes:** worst return 1062 µs into a 2667 µs cycle, and no gap between callbacks above 1.5 periods.
- **The 3 JACK xruns (128 frames) are not the engine's.** PipeWire's per-node `ERR` counter (`pw-top`) stayed at **0 for our client**, while the ATR2100x's ALSA input node went 12106 → 12108 during the same period. The xrun callback reports graph-wide xruns, including the USB device's own.
- **The control run is clean:** 128 frames, no stress, 30 min: 0 xruns, 0 lost cycles, 0 journal resyncs. So the device glitches only when the machine is under the full-stress load. That load is pathological: two threads allocating flat out, a 512 MB heap compacted every 5 s, 37 % of wall time in GC, saturating memory bandwidth. Under it, the PipeWire driver (not our callback) occasionally wakes late.
- **64 frames under full stress is the limit of this machine/device, not of the engine.** In the clean first 5 minutes: the engine was never late, but the graph skipped 107 cycles (~21/min) and reported 3 xruns. At 128 frames under the same load there were 0 skipped cycles. Our callback's worst return (1289 µs of 1333) came from a late wakeup (entry delay 1214 µs), not from our code (duration max 883 µs, engine GCs 0).
- ⚠️ **At 23:15:28, 8 minutes in, the ATR2100x disconnected from USB and re-enumerated** (kernel: `usb 1-3: USB disconnect`, then `new high-speed USB device`). Nobody touched it: **it dropped off by itself** under the load. Something to watch for with USB devices on this machine. The rest of the run wasn't against the device (PipeWire kept scheduling our node on another driver, and the 61 ms max interval is the disconnect itself). The one late callback (end 2724 µs, entry delay 2672 µs) happened at 15–20 min, after the disconnect.
- **Verdict for the exit criterion:** the engine side is met at 128 and 64 frames: zero deadlines missed because of our code, zero engine GCs, 0 bytes allocated. The system side is met at 128 frames without stress and fails at 64 frames under pathological stress. The realistic game load (B1: 100 MB/s + 512 MB heap) had 0 xruns. **For M1:** default to 64 frames, monitor PipeWire per-node errors, and offer automatic fallback to 128 when xruns repeat.
- Separately (S2 session): at 64 frames the ATR2100x's playback follower logged 4 `resync` messages in PipeWire's journal, and the JACK xrun callback did **not** report them. **For M1:** read xruns from PipeWire's per-node error counters and the clock's xrun-recover flag, not just the JACK-style callback.

## Analysis

- **Option A fails at a realistic allocation rate.** At 10 MB/s (36 gen0 GCs per minute, each about 1–2 ms) the managed callback missed 7 deadlines a minute. Whenever a GC is in progress at cycle start, the PipeWire thread blocks on the reverse-P/Invoke transition until the GC finishes. The entry delay shows it directly: p50 is 20 µs, max is 5.3 ms.
- **Tuning makes it worse, not better.** `SustainedLowLatency` with a 256 MB gen0 budget turned every GC into a gen2 with 33 ms pauses (G4, A3). Fewer GCs don't help when one GC is enough for an audible glitch, and we can't make GCs zero-probability while a UI/game, C# plugins and importers live in the same runtime.
- **Option B is immune.** A NativeAOT shared library has its own runtime and GC. The PipeWire thread enters only that runtime, and the host's suspensions don't reach it. Under 37 % host GC pause time (B2/B3), the worst callback still returned 316 µs (128 frames) / 485 µs (64 frames) into the cycle. That's the same as the idle managed baseline (A0).
- **Same code both ways.** `S1.Engine` compiles unchanged into the host (A) or into the `.so` (B). So during development the engine can run in-process (debugger, hot reload), and shipping builds use B.

## Notes / caveats

- NativeAOT on this box links with **gcc** (`<CppCompilerAndLinker>gcc</CppCompilerAndLinker>`). No clang needed.
- Fedora's SDK pulls ILCompiler 10.0.13, which has advisory GHSA-p3jp-9v83-76w9. The spike pins the patched pack via `KnownILCompilerPack Update=... ILCompilerPackVersion="10.0.15"`. Revisit when Fedora ships 10.0.15+.
- PipeWire's `ERR` counter in `pw-top` for the ATR2100x was already non-zero from earlier experiments (graph restarts, quantum changes). Our numbers come from our own client's xrun callback and timings, which start after warm-up.
- The unthrottled `--alloc` storm is far beyond any sane app, but it was useful for showing B's isolation at the extreme.
- C# **plugins** (M6) run in the host runtime by design, so they keep option A's risk. This is handled in ADR 0001.
