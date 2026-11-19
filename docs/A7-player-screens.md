# A7: the player's screens

Branch `a7-player-screens` (on top of `a6-song-tones`), 2026-11-19. Asked for by the user after the shell plan was
built: nothing a player does should need the developer tools (F1) any more.

## What it does

- **Tone** (main menu): the pedalboard in the app's own UI. The chain on the left, the selected block's controls on
  the right (on/off, move up/down, remove, every parameter, the amp model or IR, a C# plugin's mode and health, a
  CLAP/VST3 plugin's window and parameters), presets below the chain (load, save, delete), the DSP load on top.
  Confirm on a block moves into its controls; Back returns to the chain, then leaves.
- **Tuner** (main menu and pause menu): note, cents, needle, strobe, a button per string (choose one to tune to it
  only), the tuning (a searchable list), custom tunings (new, edit, delete), chromatic mode, mute while tuning,
  reference A.
- **Record** (main menu): start and stop a take, what to record, the folder. A take keeps running when the screen
  is left; the main menu says so.
- **Settings** gained: measure the latency, guitars (the one in use, calibrate another, delete), song folders
  (with remove), plugin scan and the plugins folder, crackle count, "look for devices again", WASAPI shared mode.
  These open single steps of the setup; the latency step gained sliders for setting the offsets by hand, and a
  calibrated guitar can be named.
- A list with a search field (`PickerScreen`) for everything too long for a left/right choice: effects, presets,
  amp models and IRs, tunings. For models and IRs a path typed or pasted into the search picks any other file.
- Text fields paste with Ctrl+V.

## Where the code is

- No screen: `ToneEditor` (the edits of a tone), `TunerSession`, `TakeRecording` (`AppHost.Recording`) in
  `Fretbuzz.AppCore`, each with tests. The developer record bar draws `TakeRecording` too, so there is one take,
  whichever UI started it. The developer Pedalboard and Tuner tabs still carry their own copy of the logic.
- UI layer: a slider that shows the caller's text (curves, units, a plugin's own wording) with separate pointer and
  key steps; `FocusNext`, `BeginFocusGroup` / `EndFocusGroup`; `Clipboard`.
- Screens: `ToneScreen`, `TunerScreen` + `TuningEditScreen`, `RecordScreen`, `PickerScreen`; `SetupScreen` takes a
  single step.
- `--screen tone|tuner|record|latency|guitar|folders` start there. A screenshot now waits for the scripted keys.

## Decisions

- **Sliders, not knobs; buttons, not drag and drop.** Every control works with the keyboard and with the guitar's
  few buttons, which knobs and dragging don't.
- **Plucked strings press no buttons on the Tone and Tuner screens, nor while a take runs**: there the guitar is
  being played. So these screens are left with the keyboard or the mouse.
- **The developer tools stay** on F1 as they were (they are how the engine is inspected), but no screen points to
  them for anything a player does.

## Found on the way

`Ui.PushId(string)` built its id from the wrong scope (the depth was raised before the enclosing id was read), so
widgets under a named scope changed their ids from frame to frame and lost the focus. Nothing used it before the
Tone screen. Fixed, with a test.

## Still only in the developer tools

- A second, third and fourth input (players): there is no profile screen yet (as planned in ADR 0012).
- Recording a take with its chart alignment for tuning the detection, the engine's timing figures, the song
  details (sections, audio check).

## Checked here

- All tests pass (new: `ToneEditorTests`, `TunerSessionTests`, `TakeRecordingTests`, four UI tests). Debug and
  Release build without warnings.
- Screenshots of every new screen and of the single setup steps; focus moving into a block and back, by scripted
  keys. The developer Play tab is byte-identical to `main`; the Audio tab differs only in the engine line (the
  baseline ran the in-process engine).

Not checked here: anything with sound or a guitar. No audio ran.

## To verify

See [the shell checklist](shell-checklist.md), section 5.
