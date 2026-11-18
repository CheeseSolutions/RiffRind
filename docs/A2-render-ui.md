# A2: render boundary and the UI layer

Branch `a2-render-ui` (on top of `a1-app-core`), 2026-11-19. Second milestone of the app shell (ADR 0012). The
developer app looks and behaves as before; the new UI layer shows in a gallery, `fretbuzz --gallery`.

## What it does

### Render boundary

No project other than `Fretbuzz.Render` can compile against SDL, Silk.NET or StbTrueType any more (the packages are
compile-private; Dear ImGui stays visible for the developer panels).

- `Renderer`: the window's graphics context (`GameWindow.Renderer`). Batches, render targets and the ImGui backend
  are created with it instead of a raw `GL` object.
- `GameWindow.BeginFrame(clear)` and `RenderTarget.Begin(width, height, clear)` start and clear a frame; views no
  longer call the graphics API. `RenderTarget.Texture` is a `TextureHandle`.
- `InputEvent` / `Key` / `KeyMods` / `PointerButton`: the window translates its events; `IWindowEvents`, `KeyTimes`
  and the ImGui backend take those.
- `Font` measures without a graphics context (the atlas texture is created when the first batch draws with it), so
  UI code is laid out in tests without a window.
- `DrawList` records 2D drawing in order (rounded rectangles, outlines, text, images, nested clip rectangles);
  `DrawListRenderer` draws it with one shader, edges smoothed per pixel, one draw call per run of equal clip and
  texture.
- `AppLoop` (in the app): the frame loop that was in `Program.cs`, shared by the developer window and the gallery.

### `Fretbuzz.Ui`

Depends on `Render` only. Immediate mode: `if (ui.Button("Play")) …` every frame.

- **Units**: 720 units are the window's height at scale 1; `Ui.Scale` is the UI scale setting.
- **Layout**: `BeginPanel(area)` (a column), `BeginRow([widths])` (fixed widths and shares of the rest),
  `BeginScroll(id, height)`, `Reserve(height)` for custom drawing.
- **Focus**: one widget has it. Up/Down/Left/Right go to the nearest widget in that direction, Next/Previous in
  order (Tab; also meant for a 4-string bass, which has no left and right), Confirm activates. A focused slider or
  choice uses Left/Right itself; a list uses Up/Down while it has rows that way. A scroll area follows the focus.
  The focus mark hides while the mouse is the device in use.
- **Pointer**: hover highlights, a click activates, the wheel and the scrollbar scroll, sliders drag.
- **`NavInput`**: keyboard and mouse through `Handle(InputEvent)`; any other controller through
  `Push(NavAction)` (the guitar in A4). `Ui.WantsText` says a text field is being typed into.
- **Widgets**: label, separator, button, toggle, slider, choice (steps through options in place, no popup), text
  field (`TextBuffer`), meter, virtualized list, toasts, hint bar (Confirm and Back can be clicked, so the mouse
  alone gets everywhere), disabled groups.
- **`Theme`**: flat dark; accent only for focus, selection and values; good / warning / bad; sizes.
  `StringPalette.Standard` and `.ColorBlind` (Okabe–Ito). `HighwayView` and `TabView` take their string colours from
  a `Palette` property (a setting follows in A3).
- **`Strings`**: the string table (English built in; an unknown key shows as the key).

## Checked here

- 459 tests, all passing; 23 new in `Fretbuzz.Ui.Tests`, on the draw list without a window: layout, units and scale,
  focus movement, every widget with keys and with the pointer, list virtualization (100,000 rows draw 10), scroll
  into view, clipping, toasts, the hint bar, and **no allocation in 200 frames** of a full screen with input.
- The Play (in-process engine), Pedalboard and Audio tabs are byte-identical to the screenshots from before A2.
- The gallery, driven by scripted key presses (`FRETBUZZ_KEYS`), at 100 % and 150 % with both palettes.
- Drawing the gallery takes 0.45 ms per frame on average here (Release, 1280×720, including the draw calls).
- Debug and Release build with 0 warnings.

Not checked here: the mouse (nothing on this machine can script it), high-density displays, other window sizes
than 1280×720.

## To verify

`dotnet run --project src/Fretbuzz.App -- --gallery`

1. Keyboard only: arrows and Tab reach every control (the three buttons, the settings, down into the scrolling
   part, across to the list); Enter/Space activate; Left/Right change sliders and choices; typing in "Player name"
   after Enter (Space does not start typing), Enter or Esc to stop; Page Up/Down, Home, End in the list.
2. Mouse only: click every control, drag a slider, scroll both sides with the wheel and by the scrollbars, click a
   list row twice to open it, click "Back" in the hint bar.
3. "UI scale" up to 200 % and resizing the window: the left column scrolls instead of overflowing.
4. "String colours": the swatches change (tell me if the colour-blind set should differ).
5. The developer app (`dotnet run --project src/Fretbuzz.App`) still works as in A1, including Space/Enter taps in
   the Calibration tab (key events take a new path).

## Found on the way

- **Key timestamps can be stale.** On this machine (Wayland, KWin) key presses seconds apart arrived with the same old
  event time, so keyboard taps in the Calibration tab landed far from their clicks and were ignored (found by the
  user; the same code was on `main`, where calibration had been done with strums). `KeyTimes` now uses the time it
  received a key when the event's own time is more than 50 ms old or in the future: at most about a frame late.
- **Space doesn't start typing in a text field**: its character can arrive frames after the key and ended up in the
  text. Enter or a click starts typing.

- **The bundled font has no arrows or ♭ ♯.** Noto Sans lacks U+2190–2193 and U+266D–266F, so they draw as an empty
  box. This is already visible on the highway: bend labels ("↑½") start with a box. The UI layer uses words and
  `<` `>` for now. A fix is a second font file for symbols (e.g. Noto Sans Symbols 2, OFL) or drawn arrows; not
  done here because it changes what the views draw.

## Differences from the plan

- Rounded rectangles and clipping are in `DrawListRenderer`, not in `ShapeBatch`: UI drawing must keep its order
  (text over a box over text), which two separate batches can't. `ShapeBatch` and `TextBatch` are unchanged, so the
  views draw exactly as before.
- `Fretbuzz.Views` references `Fretbuzz.Ui` for `StringPalette`: one definition of the string colours for views and
  screens.
- The choice widget steps through its options in place instead of opening a dropdown: no popup layer is needed and
  it works with two buttons.
