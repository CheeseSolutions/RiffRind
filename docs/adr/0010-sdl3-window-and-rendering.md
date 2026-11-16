# ADR 0010: SDL3 for windows and input, OpenGL 3.3 for rendering

- Status: accepted (S5, 2026-11-16). Supersedes the windowing part of ADR 0003.
- Context: PLAN §3 (UI / rendering), spike S5 (`docs/spikes/S5-rendering.md`)

## Decision

- **Windows, input and display handling: SDL3**, through `ppy.SDL3-CS` (MIT bindings, SDL itself is zlib). The game loop is ours: poll events, render, swap, pace.
- **Rendering: OpenGL 3.3 core**, loaded through Silk.NET.OpenGL's bindings (MIT, no windowing dependency) with SDL's `GetProcAddress`. The renderer only talks to an `IHost`-style interface, so SDL_GPU or Vulkan can replace GL later without touching the views.
- **Text: StbTrueTypeSharp** (MIT / Unlicense), with atlases baked at startup.
- **Dev UI: Dear ImGui stays** (ImGui.NET), drawn by our own small OpenGL backend instead of Silk's controller.
- **Frame pacing:**
  - vsync by default;
  - "sleep to the display rate" and "free" stay available for latency work, because SDL3 honours swap interval 0 on Wayland and GLFW doesn't.

## Consequences

- The dev app moved from Silk.NET windowing to SDL3 in M8 stage 1 (`src/Fretbuzz.Render`); its Wayland "no vsync" workaround is gone. ImGui.NET went from 1.90 to 1.91 with it.
- About 4 MB more native library per platform.
- ppy bundles SDL from main (3.5.x). The zlib `SDL3-CS` package tracks stable releases if we need to pin one.
- Windows and macOS behaviour is unverified until there's hardware (PLAN §9c).
