# A3: the shell

Branch `a3-shell` (on top of `a2-render-ui`), 2026-11-19. Third milestone of the app shell (ADR 0012). The app now
starts into its own screens; the developer UI is an overlay (F1).

## What it does

- **`ScreenStack` / `IScreen`** (in `Fretbuzz.Ui`): Push opens a screen over the current one, Pop goes back; changes
  take effect between frames; a screen gets back the focus it had; a screen that `DrawsOver` (the pause menu) shows
  the one below without giving it input.
- **Screens** (`src/Fretbuzz.App/Screens`):
  - *Main menu*: Continue (the last song and part), Songs, Settings, Quit; a line that says whether the audio runs.
  - *Songs*: search, the list (title, artist, length), details and the part to play, Rescan. Enter on a row or
    Play opens the song (read in the background).
  - *Play*: highway and/or tab over the whole window, a bar with song, part, time, progress and the detection score.
    Esc/Enter/Space pause, Left/Right seek 5 s, V switches the view.
  - *Pause* (also when the song ends): Resume, Restart, Settings, Leave the song.
  - *Settings*: audio on/off and its state, audio system, output, guitar input and channel, buffer, input level,
    gain, volumes, mute; UI scale, fullscreen, colour-blind string colours; view, speeds, left-handed, low string on
    top, fret numbers, detection and strictness. A change that restarts the audio waits 0.7 s, so stepping through
    devices doesn't restart the engine at every step.
- **Developer tools**: F1 switches between the screens and the former developer window (`DebugOverlay`: audio,
  pedalboard, songs, play, calibration, tuner, record bar), which covers the whole window while open.
- **Toasts**: the audio failing to start, the input or output unplugged and back, a song's audio failing, settings
  that can't be saved, a song that can't be opened.
- **F11** switches fullscreen (kept in the machine settings).
- New settings: `UiScale`, `Fullscreen` (machine), `ColorBlindStrings` (player).
- `AppHost.LoadSong` / `OpenSong`: reading a song and making it the current one (with where the player left off).
- Command line: `--screen songs|settings|play` starts on that screen (play: the last song, with `--seek`);
  `--tab <name>` starts in the developer tools as before, in their 760×720 window. The window is 1280×720 otherwise.
- Every text of the screens is looked up in the string table (`Screens/Texts.cs`).

## Checked here

- 463 tests, all passing (4 new for the screen stack). Debug and Release build with 0 warnings.
- The developer tools' Play, Pedalboard and Audio tabs (`--tab`) are byte-identical to before.
- Screenshots of every screen on a scratch configuration, driven by scripted keys: main menu, songs, settings, play
  (`--screen play --seek 30`), the pause menu; F1 twice and then into Songs gives the same frame as `--screen songs`.
- The Play screen draws in about 1 ms per frame here (Release, highway + tab, 1280×720).

Not checked here: anything with the audio running (the song moving, pausing in time, detection, the level meter,
device changes restarting the engine, unplugging), the mouse, fullscreen.

## To verify (with the cable plugged in)

`dotnet run --project src/Fretbuzz.App`

1. Without touching F1: Songs → pick a song and a part → it plays → Esc → Resume → Esc → Restart → Esc → Leave →
   back in the list → Esc → main menu → Continue plays the same song and part.
2. The same with the mouse only (the hint bar's "Back" where there is no button; pausing needs a key for now).
3. Settings: turn the audio off and on; step through outputs and buffer sizes (it restarts once, shortly after you
   stop); the level meter moves when you play; gain and volumes act at once; UI scale, fullscreen and the
   colour-blind colours (visible on the next song).
4. Settings from the pause menu: change the view or the speed, go back, resume.
5. Unplug the cable while the audio runs: a toast; plug it back: another.
6. F1 at any point, also during a song: the developer tools work as before (pedalboard, tuner, calibration,
   recording); F1 again returns to where you were.
7. Let a short song end: the "Song finished" menu appears.

## Open

- The developer tools cover the screens instead of floating over them.
- Pausing with the hands on the guitar has no gesture yet (M10).
- A missing device shows its long system id.
- The highway still draws its own small part name and time under the bar.
- Tones, the tuner, calibration and recording have no screens yet (the overlay has them); the first-run flow is A5.
