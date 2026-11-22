# ADR 0003 — Dev UI: Silk.NET + Dear ImGui (provisional until S5)

- Status: accepted for M1–M7; the windowing part is superseded by [ADR 0010](0010-sdl3-window-and-rendering.md) (S5 chose SDL3). The developer window and Dear ImGui were removed on 2026-11-19 (amendment in [ADR 0012](0012-app-shell.md))
- Date: 2026-11-16

## Context

M1 needs a minimal window for device/buffer selection, gain, meters and engine health. Spike S5 (Silk.NET vs SDL3 for the real renderer) hasn't run yet, and M1 shouldn't wait for it.

## Decision

- The M1 window uses **Silk.NET 2.22** (windowing, input, OpenGL; MIT, GLFW is zlib) with **Silk.NET.OpenGL.Extensions.ImGui** (ImGui.NET + cimgui, MIT).
- The UI only talks to the engine through `IEngine`. Nothing in the engine or the backends depends on the UI stack.
- S5 can replace the window/renderer without touching the engine. The ImGui panels themselves are portable to any backend that hosts ImGui.

## Consequences

- ➕ Working UI now, with prebuilt natives for Linux/Windows/macOS from NuGet.
- ➖ If S5 picks SDL3, the ~60 lines of window setup in `Fretbuzz.App/Program.cs` get rewritten.
- The UI thread allocates (ImGui.NET strings). That's fine: with the isolated engine (ADR 0001) the host GC can't reach the audio thread.
