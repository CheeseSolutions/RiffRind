# ADR 0002 — Native PipeWire is the primary Linux backend, JACK API the fallback

- Status: **proposed** (pending the user's review of M0)
- Date: 2026-11-15
- Evidence: [S2 report](../spikes/S2-linux-backend.md)

## Context

We need the lowest possible latency on Linux and drift-free use of separate input and output devices (Real Tone Cable in, another device out). The candidates were native libpipewire, the JACK API (served by PipeWire through pipewire-jack), and miniaudio.

## Decision

- **Primary:** native PipeWire through a `pw_filter` with DSP (float32 mono) ports and `PW_FILTER_FLAG_RT_PROCESS`, so our process callback runs on PipeWire's RT data thread. The binding is hand-written P/Invoke (`LibraryImport` + function pointers), so it also works inside the NativeAOT engine (ADR 0001).
- **Fallback:** the JACK API (`libjack.so.0`), behind the same backend abstraction, for JACK2 systems or when native PipeWire is unavailable.
- **Not used:** miniaudio, on the real-time path.
- Device drift on Linux is left to PipeWire (adaptive resampling of follower devices). Our own resampler (M3) is for Windows/macOS.

## Consequences

- Same latency and scheduling as the JACK API (measured: 64 frames, 0 xruns, worst return 173 µs into the cycle), without depending on the pipewire-jack shim.
- We own a small binding to a C API whose structs we mirror by hand. Mitigation: an offset check program against the installed headers (`spikes/Spikes.PipeWire/offsets.c`), to be turned into a test in M1.
- M1 has to replace the spike's `pw-link` shell-out with registry-based port discovery and linking.
