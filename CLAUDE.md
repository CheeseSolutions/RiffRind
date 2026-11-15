# Fretbuzz

Digital guitar amp/effects + learning/game app (Rocksmith-like). **Read `docs/PLAN.md` first.** It holds every agreed decision, the architecture, the spikes (S1–S6) and the milestones (M0–M13).

## Non-negotiables
- **Lowest possible audio latency drives every decision.** Target ≤ 10 ms round trip, excluding the output device's own latency.
- The audio thread never allocates, locks, logs or does I/O. Analysis (tuner, note detection) runs off the audio thread.
- Dependencies are **permissive only** (MIT/BSD/Apache/zlib/MPL). GPL projects are reference only. The project itself is MIT.
- .NET 10 on CoreCLR (JIT + ReadyToRun) so C# plugins can load. Whether the DSP core is managed, an isolated NativeAOT lib or native is decided by spike S1.
- Platforms: Linux (primary dev machine: Fedora, PipeWire), Windows, macOS (stub only, no hardware).
- Instruments are data (string count, tuning): 4–8 strings, bass, left-handed.
- Never commit Rocksmith decryption keys. Users provide them.

## Workflow
- One branch per milestone/spike group (e.g. `m0-spikes`, `m1-passthrough`). The user verifies before merging into `main`.
- Claude handles commits. The user adds remotes (GitHub + Codeberg) when needed. Don't push unless asked.
- Hardware: Rocksmith Real Tone Cable as input, a separate output device. Ask the user to plug in the cable when a hardware test is needed.
- Spike results go to `docs/spikes/Sx-*.md` with measured numbers. Big decisions get an ADR in `docs/adr/`.

## Current status
Plan agreed (2026-11-15). Next: M0 on branch `m0-spikes` — repo layout, S1 (managed callback under GC stress), S2 (Linux backend choice), S6 (latency measurement).
