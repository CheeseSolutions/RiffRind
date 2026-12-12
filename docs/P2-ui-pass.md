# P2: UI pass

The user (2026-11-22): "almost the whole app looks unpolished"; a full pass before specifics. This is the audit
from screenshots of every screen (scripted runs on a scratch configuration, 1280×720), what was done at the
foundations, and what is proposed per screen. **The per-screen work waits for the user's review.**

## What is wrong everywhere

1. **No hierarchy.** Panels, rows, buttons and the action a screen exists for are the same grey. Play looks
   like Quit.
2. **The focus is a thin outline** on a control of the same colour as its neighbours; list selection is a
   different blue fill. It takes a moment to find where one is.
3. **Text is cut mid-word** where it doesn't fit ("Mute the output while tu", device names).
4. **Explanations are in the smallest, dimmest text**, and they carry what the screen is about.
5. **Every screen has its own layout**: the main menu sits in the top left with half the window empty, Settings
   and Details are a centred column, Studio / Profiles / Gear are list + detail with different proportions,
   titles differ in size and position.
6. **Long forms without groups**: a profile is twelve rows mixing view, detection and navigation; Settings is
   one scroll.
7. **Toasts covered the top right**, which is where the play screen has its score and time.
8. **The play screen said things twice** (part and time in the bar and in the highway) and left a sixth of the
   highway's area empty under the neck.

## Done (foundations, `RiffRind.Ui`)

- `Button(label, primary: true)`: one accent-filled action per screen (Play in the menu and the song panel,
  Start/Resume in the pause menu, Next in the setup).
- The focused control is lighter as well as outlined.
- `TextIn` ends text that doesn't fit in "..." instead of cutting it.
- Toasts stack up from the bottom right, above the hint bar.
- Play screen: the highway no longer repeats the part and the time (`HighwayView.ShowSongInfo`), and its camera
  looks further down the neck from higher up, so the picture is used to its bottom edge.

- `Ui.Fretboard` (2026-11-25, asked for by the user: the tuner's small texts changing were barely noticeable): a
  neck seen from the player, headstock and pegs with the note names, real fret spacing, inlays; the caller draws
  strings (`FretboardString`: lit, glowing while it rings), pegs (`FretboardPeg`, with a mark: ▲ ▼ ✓) and dots
  (`FretboardDot`, a ring off the nut for an open string). Follows the profile's left-handed and low-string-on-top
  settings; staggers the pegs when the strings are close. Used by the tuner (the string to tune lit and, before a
  song, the next one still out of tune breathing; chromatic: where the heard note is on 12 frets) and the set-up
  check (open string or 12th fret, which way the saddle goes). **Not yet tried with a guitar.**

## Proposed per screen (to be agreed)

| Screen | Proposal |
|---|---|
| All | One page frame: title top left at one size, content in a column or list + detail with fixed proportions, the same margins. Section headings inside long forms. Help text at body size where it explains the screen |
| Main menu | Centre it; bigger name, the audio state as the row with a light (as in Settings); the seats panel as cards with the level. *Done 2026-11-25 (user): Continue removed; per seat player · instrument · tone dropdowns + level* |
| Songs | Rows with artist under the title; part, tuning and best score in the details as labelled facts, not three dim lines; "Import songs" out of the list's footer into the title row |
| Play | The bar: title left, score middle, time right, no key hints (they go to the pause menu); progress line thicker with section ticks; countdown before the first note and after a seek |
| Pause / practice | Practice controls and the menu as two columns on wide windows, so nothing scrolls |
| Tuner | The needle and the note name much bigger; strings as a row under it; the tuning controls in a side column |
| Studio / tone editor | **Done (2026-11-25, the user's layout):** tone dropdown + actions + recording on the left, the chain as a pedalboard on the right (`Pedalboard`, `Ui.Knob`/`Footswitch`/`Selector`) |
| Profiles / Gear | Group the rows (View · Detection · Controls); destructive actions apart and red |
| Settings / Details | Tabs or a section list on the left instead of one long scroll; Details as a table |
| Setup | The other three steps like the sound step: one thing to do, one confirmation, the rest folded |
| Hint bar | "Guitar controls asleep · wake: lowest, highest, lowest string (or G)" → shorter, with the string chips |
