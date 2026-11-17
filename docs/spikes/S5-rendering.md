# S5: Silk.NET (GLFW) vs SDL3 for the game window

**Result (2026-11-16): SDL3**, through the ppy.SDL3-CS bindings, with OpenGL 3.3 core, stb_truetype text and a Dear ImGui backend of our own. See [ADR 0010](../adr/0010-sdl3-window-and-rendering.md).

Code (removed after M9, see git history at `6b42e70`): `spikes/S5.Rendering`.

- **One program, two window/input layers** (`SilkHost.cs`, `SdlHost.cs`). Everything above them is shared:
  - a scrolling 3D note highway: lanes, strings, gems and sustain tails as instanced boxes in one draw call, rebuilt and uploaded every frame;
  - fret numbers and a HUD with `StbTrueTypeSharp` text;
  - a Dear ImGui panel drawn by our own ~150-line OpenGL backend.
- **Usage:** `S5.Rendering --backend silk|sdl [--pacing vsync|sleep|free] [--seconds N] [--notes N] [--strings N] [--driver wayland|x11] [--resize-test] [--screenshot file.ppm]`.
- **Measurements:**
  - frame interval, CPU work and time spent in the buffer swap, all after a 2 s warm-up;
  - managed allocations on the render thread and on all threads, plus GC counts.

## Results

Setup: Fedora, KDE Plasma on Wayland, RTX 3060 (NVIDIA 615.78), 60 Hz. Release build, 15 s per run (10 s for the resize and stress runs), 4× MSAA.

| | Silk.NET 2.22 / GLFW 3.4 | SDL 3.5 (ppy.SDL3-CS) |
|---|---|---|
| Vsync: interval p50 / p99 / max | 16.68 / 18.52 / 19.97 ms | 16.65 / 18.26 / 18.52 ms |
| Vsync: late frames (> 1.5 periods) | 0 / 899 | 0 / 901 |
| CPU work per frame (p50 / p99) | 0.08 / 0.17 ms | 0.08 / 0.16 ms |
| **Swap interval 0 ("free")** | **swap still blocks 16.6 ms** (also without MSAA, with Silk's default context) | swap 0.10 ms, ~6,000 fps |
| Sleep pacing (vsync off, sleep to 60 Hz) | swap blocks 15 ms; frames still on time | swap 0.09 ms, interval p99 17.3 ms |
| Programmatic resize every 20 frames | 0 late, interval p99 18.2 ms | 0 late, interval p99 20.5 ms |
| 60,000 notes (free pacing) | 0 late (vsync-bound) | interval p50 0.16 ms |
| Allocated after warm-up, all threads | **0 B, 0 GCs** | **0 B, 0 GCs** |
| First frame after process start | ~490 ms | ~250 ms |
| X11 / XWayland | crashed when forced (M7 session) | works (`--driver x11`, same timings) |
| Native libraries per platform | ~0.3 MB GLFW + Silk.NET assemblies | ~4.3 MB `libSDL3.so` (Linux x64), 3 MB `SDL3.dll` |

**The user's interactive test** (both backends, vsync on): resizing, F11 fullscreen, ImGui interaction and text at 14, 20 and 48 px. Both "felt perfectly fine and responsive, readable and good overall". The slow resizing seen in the dev app doesn't happen with the spike's own loop on either backend. The dev app keeps its Wayland workaround until it moves to SDL3.

## What decides it

Both stacks meet S5's exit criteria: monitor rate, zero allocations per frame, ImGui and text. The differences:

1. **Frame pacing control.** GLFW on this NVIDIA + Wayland setup can't turn vsync off: every swap waits for the compositor. SDL3 implements Wayland vsync itself and honours interval 0. M8 needs that control:
   - audio/video sync and A/V latency calibration want to present frames when *we* decide;
   - so does a low-latency mode that renders just before the compositor's deadline.
2. **Fallbacks:** SDL3 runs on X11 as well. GLFW crashed there.
3. **Maintenance:**
   - Silk.NET 2.x had one release in two years (2.22 in 2024-11, 2.23 in 2026-01), and 3.0 isn't out.
   - ppy.SDL3-CS ships about monthly and runs osu!lazer in production.
   - SDL itself is very actively maintained.
4. **What else SDL3 brings that M8–M13 will use:**
   - native file dialogs (the Songs tab currently takes a typed path);
   - gamepads (a foot controller or a pedal mapped as a gamepad);
   - display hotplug and content-scale events;
   - message boxes;
   - live rendering during the Windows modal resize loop (event watch);
   - SDL_GPU (Vulkan/Metal/D3D12) as a later path if OpenGL ever stops being enough, especially on macOS.
5. **Startup:** SDL3 reaches its first frame in about half the time.

## Notes and leftovers

- **SDL version:**
  - ppy.SDL3-CS 2026.1002.1 bundles SDL 3.5.0, a build from SDL's main branch, not a stable 3.4.x release.
  - If that causes trouble, `SDL3-CS` (Eduard Gushchin, zlib) tracks stable releases (3.4.20). Both are generated from the same headers, so switching is mostly a namespace change.
- **ImGui backend:** ours is ~150 lines and works on both hosts. The dev app can drop `Silk.NET.OpenGL.Extensions.ImGui` and the Silk windowing packages when it moves to SDL3 (start of M8).
- **Font:** the spike uses the system's Noto Sans. The OFL (Noto, Inter, most open fonts) isn't in the dependency license list. Shipping a font needs a decision: accept OFL for fonts, or use a font under a listed license.
- **OpenGL 3.3 core** is enough for the highway: one instanced draw, about 0.1 ms CPU. It also runs on macOS (GL 4.1, deprecated but working).
- **Not tested:** Windows and macOS (no hardware; see PLAN §9c), HiDPI scaling (this display runs at scale 1), multiple monitors with different refresh rates.
