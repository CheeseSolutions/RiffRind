# ADR 0012: The app shell: own UI layer, screen stack, application layer

- Status: accepted (2026-11-18, planned with the user); built in milestones A1–A6 (PLAN §8). The "Dev UI" decision
  was reversed on 2026-11-19: see the amendment at the end
- Context: every subsystem exists, but the only UI is the developer window (`PassThroughUi`, six ImGui tabs), and
  application state (settings, paths, presets, the engine's start/restart, chain installation) lived in its panels.

## Decisions

| Topic | Decision |
|---|---|
| UI technology | Own UI layer on `RiffRind.Render` (`RiffRind.Ui`); no ImGui in real screens |
| UI style | Immediate mode: a call per widget per frame, an ID per widget for focus; widgets write a draw list that `Render` flushes, so layout and focus are testable without a GL context; no allocation per frame |
| Navigation | Mouse + keyboard, and the guitar as controller (ADR 0013, with A4); no gamepad for now |
| Screens | A stack of screens; pause and dialogs are pushed. The engine, the song session and the tones outlive screens |
| Shell v1 | Main menu, song list, play with pause, minimal settings, first-run setup, song tones. Tone editing, the tuner and calibration details stay in the dev UI until their screens exist |
| Dev UI | A debug overlay inside the app (F1), over any screen |
| Players | Machine settings and player profiles are separate. One player in v1, no profile screen; the model holds N |
| Song tones | A song follows its chart's tones: tone names map to presets, switched at the chart's tone changes (A6, ADR 0014) |
| Look | Flat and dark; colour carries meaning; string colours only for strings and notes; large type |
| Text and scale | A string table (English only), one UI scale factor, a theme with a colour-blind string palette |
| Engine in menus | The engine runs whenever devices are configured: guitar navigation needs the input |
| Windows, packaging | After shell v1, as its own milestone; the Windows backends stay unverified until then (PLAN §9c) |

## The application layer (`RiffRind.AppCore`, A1)

The application without a screen, as `Game` is gameplay without a screen. Screens and the debug overlay get an
`AppHost` and own no application state.

- `AppPaths`: every file location: the suite's config, data and cache folders (CheeseHub config-paths.md; `riffrind --config <folder>` runs from one other folder).
- `MachineSettings` (`machine.json`): backend, input devices and gains, output, buffer, levels, A/V offsets per
  output, record and song folders, which player is active.
- `PlayerProfile` (`profiles/player<N>.json`): tone (the chain), tuning and custom tunings, view settings, detection,
  calibrated guitars, the last song. **Player k plays input k**; adding an input adds a player, and a player who
  leaves keeps their file.
- `SettingsStore`: the current records; a change replaces a whole record, raises `Changed` and is saved half a
  second later (atomically). `Play` is the `IPlaySettings` of the active player on this machine.
- `EngineSession`: starts the engine with the machine's devices and **restarts it by itself** when devices, channels,
  the buffer size or the mode change (there is no "restart" flag for callers to get right). It sends a level to the
  engine only when that level changed, because a screen may override one meanwhile (the tuner mutes, calibration
  silences the guitar). `Stopping` tells tap readers before the stream goes.
- `ToneService`: `ChainHost`, the presets, each player's chain on their input; re-installs chains when plugins
  appear or the number of players changes.
- `AppHost`: composes the above with the plugin library, the native plugin catalog, the song library and the song
  session. The app passes in what it offers (song formats, folders it finds itself): composition stays at the edge.

Migration: versions 1 and 2 kept everything in `settings.json`. It is read once and split; the file itself is left
untouched (a backup, and what an older build still reads). What was shared before (tuner, view, detection, guitars)
goes to the player who had the tuner; every player keeps their input's chain.

## Consequences

- `RiffRind.App` no longer has settings, presets or paths of its own; `ViewSettings` moved to `Game` so that a profile
  doesn't depend on the renderer.
- The dev panels take an `AppHost`. Their `Func<Settings>` / `Action<Settings>` pairs and the restart flag are gone.
- Not moved yet: `RocksmithKeys.DefaultPath` (still its own path logic) and the calibration logic inside
  `CalibrationPanel` / `GuitarCalibration` (A5 moves it when the setup screen needs it).

## The UI layer as built (A2)

- `RiffRind.Render` is the only project that sees the window and graphics libraries: `Renderer` stands for the
  graphics context, `InputEvent` for window events. `DrawList` (a recording of 2D drawing) is the seam between the
  UI and the renderer; `DrawListRenderer` draws it in order with one shader.
- `RiffRind.Ui`: layout in units (720 per window height × the UI scale); panels, rows, scroll areas; widget ids
  hashed from labels; focus moved spatially by Up/Down/Left/Right and in order by Next/Previous; `NavInput` takes
  keyboard and mouse events and pushed actions from other controllers.
- No popup layer: a choice steps through its options in place, toasts are drawn last.
- `StringPalette` lives in `Ui` (`Theme.Strings`); the views take it as a property, so `Views` references `Ui`.
- Screens look texts up in `Strings`; `Theme` is a record, so a variant is `theme with { … }`.

See [A2-render-ui.md](../../work/milestones/A2-render-ui.md).

## The shell as built (A3)

- `ScreenStack` and `IScreen` are in `RiffRind.Ui` (they need nothing else, and are tested there); the screens are in
  `RiffRind.App/Screens` and get a `ShellContext` (the `AppHost`, the UI, the stack, the window).
- One frame: `AppHost.Update`, then either the screens (`Ui` → `DrawList` → `DrawListRenderer`) or, while F1 has
  them open, the developer tools (ImGui) over the whole window. Events go to whichever is showing.
- Views are drawn into render targets and placed in the draw list as images, so the bar and menus draw over them.
- Settings that restart the audio are applied after they have stood for 0.7 s.

See [A3-shell.md](../../work/milestones/A3-shell.md).

## Amendment (2026-11-19, P1): no developer window

The user's decision: the developer window goes away completely; F1 hides no logic. Everything it could do that the
screens couldn't was moved into the screens, then `DebugOverlay`, its panels, the ImGui backend and the ImGui.NET
dependency were deleted. This replaces the "Dev UI" row above and the F1 half of "One frame" in "The shell as built".

| It was in the developer window | It is now |
|---|---|
| Seek bar, song volume, score details, restart with a fresh score | Pause menu (`PauseScreen`) |
| Recording a take for tuning the detection | Pause menu; "REC take" in the play bar; stops when the song is left |
| A second to fourth input (player) | Settings → Players (add, remove the last, choose who the settings are for) |
| Engine timing figures, glitch breakdown, plugin scan errors and log, song import errors, full re-import, settings load errors | Settings → Details (`DetailsScreen`, `--screen details`) |
| "Switch to N frames" after repeated glitches, output meter | The audio rows of Settings and of the setup (`AudioSection`) |
| Offsets back to 0, the output's reported latency, out-of-tune and low-level warnings after a guitar calibration | The latency and guitar steps (`SetupScreen`) |
| Song details (tempo, sections, parts, technique counts, tones) | `SongDetailsScreen`: "Details" in the song list, "About this song" in the pause menu (`--screen songdetails`) |
| Preview playback from the list | Dropped |

Consequences: `IScreen.Hide` is gone (nothing covers the screens any more); `--tab` is gone; the app project needs
no unsafe code; there is one UI technology in the repository.

## Amendment (2026-11-27, cleanup 2)

- `ViewSettings` moved from `Game` to `AppCore`: it is a profile's preference. The views take their own `ViewOptions`
  (drawing terms, string colours as a function), filled by the app's `ChartViewsPanel`.
- `StringPalette` stays in `Ui`, but `Views` no longer references `Ui`.
- `Ui.Dropdown` (P2) is a popup layer after all: one list drawn over everything in `Ui.End`. "No popup layer" above
  is history.
- See `work/milestones/cleanup-2.md`.
