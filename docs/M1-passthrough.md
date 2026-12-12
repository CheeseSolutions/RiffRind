# M1 — Pass-through

Plug in the Real Tone Cable, hear the clean guitar, with the round trip shown and measured.

## What's in it

| Part | Where |
|---|---|
| Pass-through kernel: input gain, output volume (ramped per block), meters, clip/late/skipped/xrun counters, callback timing, allocation check | `src/RiffRind.Audio/EngineCore.cs` |
| C ABI types and the backend interface | `src/RiffRind.Audio/EngineAbi.cs`, `IAudioBackend.cs` |
| **PipeWire backend** (ADR 0002): `pw_filter` on PipeWire's RT thread; devices found and linked through the registry; relinks a device that disappears and comes back (USB re-enumeration, seen in S1); software latency read from our ports' `Latency` param | `src/RiffRind.Audio.PipeWire` |
| JACK fallback backend | `src/RiffRind.Audio.Jack` |
| Engine API, used in-process or through the NativeAOT library (ADR 0001) | `src/RiffRind.Engine`, `src/RiffRind.Engine.Native` |
| Window: device/channel/buffer selection, gain, meters, health, "switch to a bigger buffer" hint, settings in `~/.config/CheeseHub/RiffRind/settings.json` (ADR 0003) | `src/RiffRind.App` |
| Headless check tool | `tools/RiffRind.Probe` |
| Offsets of the hand-written PipeWire binding vs. the C headers | `tools/pw-offsets.c` |

The default buffer is **64 frames**, following S6 (≈ 7 ms guitar → wired output on the reference machine).

## Build and run

```sh
scripts/publish-engine.sh                     # NativeAOT engine → artifacts/engine/<rid>/
dotnet run --project src/RiffRind.App         # copies the engine next to the app; falls back to in-process if missing
dotnet run --project src/RiffRind.App -- --in-process   # development: engine shares the app's runtime (GC-exposed)
```

Headless:

```sh
dotnet run --project tools/RiffRind.Probe -- --native list
dotnet run --project tools/RiffRind.Probe -- --native --in <input id> --out <output id> --frames 64 --seconds 30 run
```

## Health counters (what the window shows)

- **Late callbacks:** our callback returned after the end of its cycle. That's our fault.
- **Skipped cycles:** the stream position jumped; the graph didn't run a cycle at all. Not caused by our callback (S1: device/driver under load).
- **Backend xruns:** PipeWire's xrun-recover flag on the clock, or the JACK xrun callback.
- **Engine GCs / bytes allocated in callback:** must stay 0 with the native engine.
- The first 0.5 s after a start are ignored: the graph reconfigures (quantum, links) while we join it.
- 3+ glitches within 10 s at a small buffer → the window offers the next size up.

## Measured during development (reference machine, ATR2100x in/out, muted)

| | 64 frames | 128 frames |
|---|---|---|
| Software round trip (from the backend) | 4.67 ms (112 + 112 frames) | 7.67 ms (176 + 192) |
| Same, from the S6 report tool | 4.67 ms | 7.67–8.00 ms |
| Callback duration p99 / max | 5 / 8 µs | 5 / 21 µs |
| Glitches, engine GCs, bytes allocated in callback | 0, 0, 0 | 0, 0, 0 |

- Device drop-out simulated with a null sink destroyed and re-created under the same name: links dropped and came back without a restart.
- JACK fallback through the native engine: same latency, 0 glitches.

## Verification (by the user)

1. Plug in the Real Tone Cable and wired headphones/speakers (not HDMI or wireless, so we measure our own part).
2. `scripts/publish-engine.sh && dotnet run --project src/RiffRind.App`
3. Pick **Input** = Rocksmith cable, **Output** = the wired device, **Buffer** = 64. Play: clean guitar, no crackles. Watch **Glitches** stay at 0 for a few minutes. Set the input gain so loud playing peaks around −6 dBFS without CLIP.
4. Note the **software round trip** in the window.
5. **Round trip, estimated (decided 2026-11-16: no 3.5 → 6.35 mm adapter, so no electrical loopback):** total ≈ the window's software round trip + the converter/USB latency PipeWire doesn't report. S6 measured that hidden part at **3.1–3.4 ms** for a USB input (ATR2100x) + the onboard analog output, and we assume the Real Tone Cable is similar. At 64 frames that gives ≈ 3.7 + 3.3 ≈ **7 ms**, inside the 10 ms target. If an adapter turns up later, the exact measurement is
   `dotnet run --project spikes/S2.Backends -c Release -- --backend pipewire --frames 64 --loopback --duration 20 --click 0.05 --in 'Rocksmith' --out '<wired output>'` (S2.Backends was removed in the post-M9 cleanup; the loopback mode is in git history at `6b42e70` and would move to `rrprobe` if needed)
   with the headphone output plugged into the cable's guitar plug (output volume low first).
6. Close and reopen the app: devices, buffer and levels are restored, and it starts on its own.

## Verified (2026-11-16, by the user)

Real Tone Cable → RiffRind (native engine, PipeWire, 64 frames) → wired output: clean guitar, glitch counter stayed at 0, settings restored on relaunch. Round trip estimated at ≈ 7 ms (step 5).
