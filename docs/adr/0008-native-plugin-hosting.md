# ADR 0008: CLAP and VST3 plugins run inside the engine

- Status: accepted (M6b, 2026-11-16)
- Context: ADR 0001 (NativeAOT engine), ADR 0007 (C# plugins)

## Context

Native plugins are machine code with no garbage collector. Unlike C# plugins (ADR 0007), running them on the audio thread brings back no GC risk. The two options:

- **In the engine process, on the audio thread.** No added latency. A crashing plugin takes the app down.
- **In a separate process** (Bitwig-style sandboxing). Crashes are contained. Audio crosses a process boundary every block, which costs at least one buffer of latency (the same trade-off as Isolated C# plugins), plus IPC, and the plugin's editor runs in the other process.

Latency drives every decision here (CLAUDE.md).

## Decision

- Plugins run **in the engine library, on the audio thread**, called from the chain like built-in effects (`"type": "native"`).
- The engine owns all plugin interaction:
  - loading and the CLAP/VST3 host interfaces (implemented in C# over the C ABIs; the headers in `third_party/` only build the test plugins);
  - processing;
  - the main-thread work: timers, fds, callbacks;
  - the editor windows (X11, Win32).
- The plugins' "main thread" is the app's UI thread, which calls the engine API (`rr_native_*`) and runs `rr_native_idle` every frame.
- The audio thread never waits. It takes an instance with a try-lock. The main thread holds that lock only for deactivation, for parameter flushes while audio isn't running, and for teardown; during those the block passes its input through.
- Parameter changes go from the UI to the audio thread through a lock-free queue as plugin events (CLAP events, VST3 IParameterChanges). Edits the plugin makes itself (its editor) come back through output events or VST3 performEdit.
- Scanning loads each plugin file in a **child process** (`riffrind --scan-plugin`), so a plugin that crashes on load can't take the app down. Results are cached per file and modification time.
- Plugin state (CLAP state; VST3 component + controller state) is stored base64 in the chain block (`"state"`), so settings and presets carry it.

## Consequences

- No added latency beyond what the plugin reports (shown in the block).
- A buggy plugin can crash the app while processing. Scanning is protected; running isn't. If this becomes a problem, an opt-in sandboxed mode (+1 buffer, like Isolated C# plugins) can be added per block later.
- Editors on Linux are X11 windows (through XWayland on Wayland desktops), because that is what CLAP and VST3 editors support there.
- At most 32 native instances. Activation uses blocks of up to 4096 frames.
- Windows (Win32 editor windows, VST3 COM byte order) and macOS (no editors, no bundle entry) are unverified or missing; see PLAN §9c.
