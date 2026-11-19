# P1: polish

From a shell to a completely usable app, before M10. Branch `p1-polish`. The list comes from the user's use of the app.

## Done

- **Symbols**: arrows, ♭ ♯ and shapes from Noto Sans Math (`Font.Ranges`); note names with ♯ and ♭ in the screens.
- **No developer window** (user's decision, 2026-11-19: "F1 should hide no more logic at all"). `DebugOverlay`, its
  panels (Audio, Songs, Play, Calibration, record bar), `ImGuiBackend`, the ImGui.NET package, `--tab` and
  `IScreen.Hide` are deleted. What only the developer window could do is in the screens now; the table is in the
  amendment of [ADR 0012](adr/0012-app-shell.md). In short:
  - Pause menu: a position slider (seek anywhere; Left/Right ±5 s while playing stays), song volume, the score in
    detail, restart with a fresh score, recording a take for tuning the detection.
  - Settings → Players: up to four inputs, and whose settings are shown.
  - Settings → Details (`--screen details`): engine timing, glitch breakdown, song import errors, plugin scan errors
    and log, Rocksmith keys, the settings files. Technical readouts, in English, rebuilt twice a second.
  - Audio rows: output meter; "switch the buffer to N" after three glitches within ten seconds.
  - Latency step: "Back to 0 ms", the output's reported latency. Guitar step: out-of-tune and low-level warnings.
  - A settings file that couldn't be read is a toast at start.
  - Song details (`SongDetailsScreen`, `--screen songdetails`): length, tempo, sections, and per part the tuning,
    note / chord / bend counts, techniques and tone names. "Details" in the song list (the song is read in the
    background), "About this song" in the pause menu. The lines are a list, so keyboard and guitar scroll them.
- **Dropped with it**: the preview player of the developer Songs tab.

## Checked here

All tests pass; Debug builds without warnings. Screenshots of Settings (Players), Details and the pause menu with a
seek by scripted keys (0:31 → 0:46, the highway followed), and the song details of the Technique Tour, on a copy of the real configuration with the audio running.

Not checked here: a detection take from the pause menu, a second player with a real second input, the buffer
suggestion under real glitches.

## To verify

[The shell checklist](shell-checklist.md), section 6.
