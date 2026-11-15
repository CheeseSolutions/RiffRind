# ADR 0001 — The audio engine is an isolated NativeAOT library (option B)

- Status: **proposed** (pending the user's review of M0)
- Date: 2026-11-15
- Evidence: [S1 report](../spikes/S1-gc-stress.md)

## Context

The app runs on CoreCLR (JIT + ReadyToRun) so that C# plugins can load at runtime. Any CoreCLR GC suspends every thread that is running managed code. That includes a real-time audio callback that allocates nothing, because the callback blocks on entry while a GC is in progress. At 64–128 frames (1.33–2.67 ms) one gen0 pause is enough to miss a deadline.

S1 measured this. With the engine in the host runtime (option A), a game-like 10 MB/s allocation rate caused about 7 xruns a minute. GC tuning (`SustainedLowLatency`, a large gen0 budget) made pauses rarer but longer, and still glitched. With the same engine compiled as a NativeAOT shared library (option B), there were zero xruns at 128 and 64 frames, even with the host GC paused 37 % of the time.

## Decision

1. **The real-time engine (graph executor, built-in DSP, backends) is built as a NativeAOT shared library** (`libfretbuzz_engine.so` / `.dll` / `.dylib`) with its own runtime and GC. The CoreCLR app loads it with `NativeLibrary.Load` and talks to it only through a **C ABI**:
   - control: function exports (create/destroy, build/swap graph, set parameter, …)
   - data: lock-free SPSC rings in **native memory** (commands in, meters/analysis taps/events out), with no managed object crossing the boundary
2. **The engine must never allocate on the audio thread**, which is enforced by tests (bytes allocated per callback = 0). It should also allocate very little anywhere, so its own GC effectively never runs. The engine runtime's GC count is exposed as a health metric.
3. **The engine code also compiles as a normal managed assembly**, so it can run in-process (option A) for development and debugging and in unit tests. Shipping builds use the NativeAOT library. S1 shows the same source works both ways.
4. **Analysis (tuner, note detection) runs in the host runtime** on its own thread and reads raw input from a native-memory ring. A host GC pause there only delays analysis, which is allowed (20–60 ms detection latency budget).

## Consequences

- ➕ The real-time path is immune to the app's GC: UI, game, importers and libraries can allocate freely.
- ➕ It's still C#, so there's no second language for the core. Option C (native C++) is not needed.
- ➖ Two runtimes in one process: a few MB more memory, and the engine's static state is separate from the host's.
- ➖ Builds need a per-RID NativeAOT publish and a native toolchain (gcc/clang on Linux, MSVC on Windows, Xcode on macOS). CI must publish the engine per OS.
- ➖ The boundary must be designed carefully: blittable structs, versioned exports, native-memory rings. No exceptions may cross it.
- ⚠️ **C# plugins (M6) run in the host runtime** (they are loaded with AssemblyLoadContext, which NativeAOT can't do), so they keep option A's GC exposure. To be designed in M6. Candidate approach: plugins run on a host-runtime worker thread, fed by the engine through rings with **one extra buffer of latency** for plugin sub-graphs only, so a host GC pause shows up as a dropout in that sub-graph and never as an engine xrun. The built-in amp/effects chain stays in the engine at zero added latency. Native plugins (CLAP/VST3, M6b) are hosted inside the engine and are not affected.
- ⚠️ The ILCompiler pack shipped with Fedora's SDK (10.0.13) has a known advisory. We pin the patched pack until the distro catches up.
