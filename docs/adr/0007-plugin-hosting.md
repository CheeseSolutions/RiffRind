# ADR 0007: C# plugins run in the app, isolated by default

- Status: accepted (M6, 2026-11-16)
- Context: ADR 0001 (the engine is a NativeAOT library with its own GC)

## Context

The engine is a NativeAOT library. It has its own runtime and garbage collector and never allocates, so the app's GC can't pause the audio thread. C# plugins can't be loaded into that runtime: NativeAOT has no JIT and no `AssemblyLoadContext`. They have to run in the app's CoreCLR runtime, and that runtime's GC can suspend any thread that runs managed code.

So a plugin that runs on the audio thread brings back the risk ADR 0001 removed. A GC caused by the UI (or by the plugin itself) can stall the audio callback for a few hundred µs to a few ms.

## Decision

Each plugin block has a mode, saved in the chain (`"inline": true`):

- **Isolated (default).** The engine copies the block's input into shared memory, wakes a worker thread in the app and plays the *previous* block's result. The worker has real-time priority (rtkit on Linux, MMCSS "Pro Audio" on Windows). This adds exactly one buffer of latency (2.67 ms at 128 frames, 48 kHz). If the worker is late (a GC, a slow plugin), the engine plays that block dry and counts a miss. The audio thread never waits for the app.
- **Inline.** The engine calls into the app from the audio callback (an `UnmanagedCallersOnly` function pointer). No added latency, but a GC in the app can cause a click.

Engine side (ABI v5): a `plugin` block holds a bridge id. A bridge is 64 B of header, 4 slots and planar buffers for up to 8192 frames, allocated by the engine and mapped by the app. One wake word (futex on Linux, `WaitOnAddress` on Windows, polling on macOS) serves all isolated bridges. The engine never blocks on it.

App side (`RiffRind.Plugins`):

- each assembly loads into its own collectible `AssemblyLoadContext`, from bytes (no file lock);
- the SDK is shared with the host;
- a file watcher triggers a reload 400 ms after the last change;
- a reload builds new plugin objects with the same parameter values, which the processing thread picks up at a block boundary. The old objects are disposed on the UI thread and the old context unloads.

Safety nets:

- an exception stops that plugin; the block then passes through until the user restarts it;
- the processing thread counts allocations (`GC.GetAllocatedBytesForCurrentThread`), and the UI shows them;
- the RR0001 analyzer, shipped in the SDK package, flags allocations in audio-thread code at build time.

## Consequences

- Isolated plugins cost one buffer each. Two isolated plugins in a row add two buffers. Putting them next to each other doesn't merge them.
- The isolated protocol assumes a steady block size. When it changes, the first block after the change is silent. That happens only on a device restart.
- A sample rate change rebuilds the plugin objects (`Prepare` with the new rate).
- At most 32 plugin blocks over all inputs.
- Unloading only works if nothing outside the plugin holds its objects. The host copies the plugin's `EffectInfo` into SDK-only objects for that reason, and drops objects of effects that disappeared in a reload.
- Not verified on real Windows yet (MMCSS, `WaitOnAddress`), like the rest of the Windows audio code (PLAN §9c).
