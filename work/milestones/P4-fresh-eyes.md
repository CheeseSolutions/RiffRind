# P4: a fresh-eyes review of the UI, the UX and the assets

The user (2026-12-14): "Is the UI/UX good? Do the assets look good? Is there anything looking temporary? No usual
gestures supported? Basically we should see where assets, UI or UX should be improved."

How it was looked at:
- **Stills** of the build of 2026-12-13, on a scratch copy of the user's configuration (the app itself with
  `RIFFRIND_SCREENSHOT`, `--screen` and `RIFFRIND_KEYS`): every menu screen, the first run (an empty
  configuration), play in highway and tab view, pause, three lesson steps, the light variant.
- **Code reading** for the gestures and for placeholder assets, texts and empty states: file and line given, not run.
- Nothing was clicked, played or heard.

## Verdict

The menus hold together: Songs, Learn's three columns, Studio's pedals, Settings, Reference, the highway with
hands, the tab view and the keyboard staff look finished. What reads as unfinished is (1) the screens the
face-lift did not reach (play bar, lessons, sync, setup steps, pause), (2) a mouse that does half of what a desktop
mouse does, (3) missing imagery and first-run content, (4) engineering words on the first screens.

## A. Bugs met on the way

| # | What | Where |
|---|---|---|
| A1 | **Song details crashes** on Hurricane (`--screen songdetails`): index out of range, `theory.Progressions[i]` | `src/RiffRind.App/Screens/SongDetailsScreen.cs:162` |
| A2 | Keyboard players see 141 of 142 lessons locked as "This lesson isn't written yet" (they are guitar lessons, not unwritten) | `LearnScreen.cs:164-167`, `Curriculum.cs` (`For = Guitar`) |
| A3 | The tuning editor throws edits away on Back without asking | `TuningEditScreen.cs:91` |
| A4 | Studio's hint bar says "Select / grab a knob" on the Recorder page | `StudioScreen.cs` |

## B. Gestures and conventions missing (code reading)

**The mouse**
1. The play screen ignores the mouse: no click to pause, no seek on the progress bar, no way out without a key
   (`PlayScreen.cs:115-179`, `:278-287`).
2. Only the left button reaches the UI (`NavInput.cs:93`): no right-click menu, no mouse Back button (the window
   already reports X1/X2, `GameWindow.cs:192`).
3. Icon buttons have no tooltips although each is given a name (`Gui.Widgets.cs:161`): pedal ‹ › ✕ +, list tools,
   the star, the window buttons.
4. Double-clicking a song moves the focus to its panel; it does not play (`SongsScreen.cs:117`).
5. No file drop on the window (songs, NAM models, IRs); no drag to reorder pedals or profiles.
6. Knobs and sliders: no fine adjust with Shift, no double-click to reset, no typed value; the wheel does nothing
   on sliders and closed dropdowns. The open dropdown's scrollbar cannot be grabbed (`Gui.Dropdown.cs:138`).
7. No cursor shapes (I-beam over text, hand over links).

**The keyboard**
8. No undo outside text fields; removing or resetting a pedal and removing a player do not ask
   (`Pedalboard.cs:310-316`, `SeatsPanel.cs:69`).
9. Delete does not delete the chosen list item, F2 does not rename, no type-to-search in lists (decided: letters
   are hotkeys), Backspace is Back, no Alt+Enter, no Ctrl+Q, no help overlay (F1), no rebinding.

**The window and the session**
10. Size and position are not remembered (always 1280×720, `AppWindow.cs:55`); no minimum size; the window icon is
    not set at run time (`GameWindow.cs:43`), so a tar.gz or `dotnet run` shows a generic icon.
11. No pause when the window loses focus; Quit and closing the window do not ask, even while recording.
12. No screen transitions, no "reduce motion" setting (`Gui.Animate` exists), no UI sounds, no gamepad.
13. Progress of long jobs is a sentence ("Scanning 54 / 888", "Loading..."); `ProgressLine` exists and is not used.

## C. Looks temporary

**Screens the face-lift did not reach (stills)**
1. **Lessons:** a "read" step is two paragraphs at the top left of an empty black page; posture and technique
   lessons have no pictures (263 read steps, about 53 figures).
2. **Play bar:** small grey text, keys as a sentence, the score twice (bar and highway), "Lead" beside "lead",
   "MISS" in mid-air. A song's end is "Song finished" over one line of numbers: no result screen.
3. **Song sync:** no header or back button, ten equal grey buttons, keys as a sentence.
4. **Setup steps:** "Your guitar" is one wide Start button on an empty page; Latency is three wide numbered
   buttons; the set-up check lists "string 1 (E4): –" six times.
5. **Pause / practice:** full-width buttons, scrolls at 720p, small sections of the strip have no names.
6. **Leftovers:** the Theme row is still "< RiffRind >"; dropdown arrows are 6 pixels; dropdown values are centred
   in some rows and left in others; the pedal's "‹ › Reset ✕" strip floats above it and is cut at the scroll edge;
   the tuner's readout is above the gauge and its strobe reads as a barcode.
7. **Light variant:** the cream banner turns black on a white page; it reads as inverted, not designed.

**Assets**
8. The cheese-pick logo exists (`packaging/icon/`) and is nowhere in the app: the main menu is a word over a
   half-empty page.
9. Amps and cabinets are dark boxes with a text "logo" and striped "grille cloth"; amp, cab and their sims share
   one near-black. CLAP/VST3 plugins are a grey box and a parameter list.
10. Every song without a cover has the same grey tile with initials.
11. No screenshots in the README ("Not yet") or the AppStream metainfo; the README's "Updating: Not yet" and "125
    lessons" are out of date.
12. No sounds for results or menus; the metronome is a sine blip.

**First run and content**
13. A guitarist's Songs screen is empty: a sentence and a raw path. A guitar demo chart exists (`DemoChart`) and is
    not in the library.
14. The built-in "Amp + cab" tone opens with empty amp and cab slots (no models ship).
15. Empty states are one dim sentence each; hints assume a Real Tone Cable.

**Words**
16. On the first screens: "Seat 1", "a gear", "128 frames", "DSP load", "Buffer (frames)".
17. Developer features offered to everyone: the pause menu's "Record a take for tuning the detection"; C# plugin
    pedals with µs readings, "Allocates: can click" and Thread / Callback.
18. "(s)" plurals, "Loading..." beside "Checking…", raw Markdown in What's New, hard-coded English in
    `DetailsScreen`, `TunerPanel`, key names.

## The order of work (each its own branch and pull request)

1. **Bugs and cheap gestures.** Done, see below.
2. **The play screen's chrome and a result screen.** Done, see below. One HUD (the score once, part and tone named), keys in the
   shared hint bar (`NavHints`), a designed end-of-song result.
3. **Lessons and setup steps.** A lesson page with a place for a figure on every read step; figures for posture
   lessons (ghost-hand stills are the cheapest source); setup steps as one deed each; the set-up check's results
   as a table.
4. **First run.** The guitar demo song in the library; the logo on the main menu; designed empty states with their
   action; a default amp + cab that sounds (to decide: ship a permissive model and IR, or build the tone from the
   built-in sims).
5. **Words.** One pass over `Texts.cs`: "Player 1" for "Seat 1", plain words for frames and DSP load, plural
   templates, developer features behind Settings → Details.
6. **Leftovers and larger gestures.** Theme dropdown, dropdown arrow, pedal tools, light variant; then file drop,
   drag to reorder pedals, undo on the pedalboard, right-click menus, transitions with "reduce motion"; and what
   package 1 left (below).
7. **Imagery** (`docs/ui-assets.md` backlog): amp and cab faces, cover tiles with a hue per artist, a backdrop,
   screenshots for the README and metainfo, result and menu sounds.

## Package 1: what was done (branch `fresh-eyes-1`)

| What | Where |
|---|---|
| A1: song details reads the part's own sections, as its theory does | `SongDetailsScreen` |
| A2: a lesson for another instrument says so (`learnui.other`) | `LearnScreen` |
| A3: the tuning editor asks before changes are lost | `TuningEditScreen` (`Edited()`) |
| A4: the Recorder page has the form's hints | `StudioScreen` |
| Tips: what an icon button does, after the pointer rested on it for half a second; disabled ones too | `Gui.Tip`, `IconButton(tip:)`, `RowTool(tip:)`, list tools, the window's buttons; `tip.*` in `Texts.cs`, `ui.list.*` and `ui.frame.*` in `Strings.cs` |
| A mouse's Back button is Back | `NavInput` (X1) |
| Play: a click on the views pauses, a click on the bar's bottom edge goes there (the line is thicker under the pointer), another window taking the focus pauses | `PlayScreen`, `NavInput.FocusLost`, `Gui.Pointed` |
| A double-click on a song plays it | `SongsScreen` |
| The Delete key is the delete tool of a focused list (gear, profiles, tones, takes) | `Gui.ListTools(list:)`, `RecorderPanel` |
| Removing a pedal asks first | `Pedalboard.DrawStrip` |
| The window comes back at the size it was closed at (and maximized), and goes no smaller than 800×450 | `MachineSettings.WindowWidth/Height/Maximized`, `AppWindow`, `GameWindow.MinimumSize` |

**Left out of package 1, with the reason:**
- *Wheel, Shift and double-click on sliders and knobs:* a knob or slider doesn't know its default (no caller passes
  one), and the input layer doesn't keep held modifiers; a wheel on sliders inside a scrolling page would change
  values while scrolling. Goes to package 6 with the defaults plumbed through.
- *F2 to rename:* no list has an Edit tool; names are fields beside the list.
- *Asking before a player is removed from a seat:* nothing is lost (the profile stays; two clicks seat it again).
- *Asking on quit while recording:* `TakeRecording.Dispose` ends the take when the app closes.
- *The window icon at run time:* the icon's PNG is made into `obj/` by the suite's build and is not beside the
  app; on Wayland a window's icon comes from the desktop file anyway. Needs a build step: package 4, with the logo.

**Checked:** `UiTests` (tips, the Delete key, the Back button, lost focus); stills of song details on Hurricane
(draws) and of the question on leaving the tuning editor. **Not checked** (a still can't show a pointer): the tips
by eye, the clicks on the play screen, the double-click, the Back button on a real mouse, the pause when another
window is chosen, the window's size coming back.

## Package 2: the play screen's bar and the song's result (branch `fresh-eyes-2`)

| What | Where |
|---|---|
| The score once: the bar says it only when the picture doesn't (a tab or a staff alone) | `IPartViews.Draw` returns whether the picture has it; `PlayScreen.Player.ScoreInView` |
| Part and tone as one line ("Lead · tone: lead") in place of "Lead" beside "lead" | `play.part.tone` |
| The keys as caps with their deeds, as the hint bar writes them | `Gui.KeyHints`, `Gui.KeyCap` (the hint bar draws its caps with it too) |
| A song's end: the share of the notes hit in the grade's colour, a word for it, and tiles (notes, best streak, timing in words, techniques, the best before); "Play again" is the main button | `PauseScreen.Result`, `DrawResult`; `Practice.Grade` is the one rule for a section's mark and a song's result |

Seen in stills: the bar in highway and tab view; the result with made-up numbers (nothing is judged without a
guitar; the made-up numbers were for the still only and are not in the code). **Not checked:** a real result after a
played song, the result for two players (one under the other), "MISS" still stands in mid-air (the views' own).

## Package 3: lessons and setup steps (branch `fresh-eyes-3`)

**Done**
- **A lesson's page** has the page header every other screen has (the lesson's name, the back button for the
  pointer, the window's buttons); its own heading line and "Step 2 / 5" are gone, the strip of steps says it.
- **A picture of the hands for a read step:** `HandsFigure` (`Learn/Model.cs`, made by `LessonBuilder.HandsAt`): the
  highway with the ghost hands at one moment of a small chart, standing still, drawn by the lesson's own views
  (`LessonScreen.DrawHands`). The first lesson uses it twice: "Holding the pick" (the picking hand on the open low
  string) and "The fretting hand" (four fingers down from the 5th fret).
- **Set-up check:** the strings are a table ("String 1 (E4)" · how it stands), not six lines of "string 1 (E4):  –";
  its buttons are as wide as their words, "Done" is the primary one once all strings are measured. `Gui.InfoRow` is
  the row that only says something.
- **Latency:** two groups, "Measure" (tap with, then the three tests as rows with "Start") and "By hand" (the two
  sliders, the reset, what is saved as the group's note), instead of three wide numbered buttons.
- **Your guitar:** a group that says whether this guitar was measured, with the deed beside what it does ("Start" /
  "Measure again").

**Left out, with the reason**
- "Sitting with the guitar" and the other posture steps without a hand in them: the ghost hands have no body, so
  there is no picture to take; they need drawn art (package 7's list).
- Hands figures for the other technique lessons (hammer-ons, bends, muting, barre: about 200 read steps): each needs
  its moment chosen and looked at; the mechanism is there, the first lesson shows it.
- A hands figure for keyboard lessons: there are none for the keyboard yet.

**Checked:** stills of `learn:P1.1:2`, `learn:P1.1:3`, `learn:T2.1:2`, `intonation`, `latency`, `guitar`; build,
format, tests.
**Not checked:** nothing clicked; the hands figure on a bass, left-handed, and with the hands switched off in the
profile (the figure forces them on); the calibration and the latency tests run from their new rows; the set-up
check's rows with real measurements.

## Package 4: the first run (branch `fresh-eyes-4`)

**Done**
- **The logo** is in the main menu's banner and is the window's icon at run time (`assets/ui/logo.png`, drawn from
  `packaging/icon/icon.svg` by `scripts/logo.sh`; `GameWindow.Icon`). Wayland takes the icon from the desktop file
  and ignores the window's, so this shows on X11, on Windows and in a run from the build folder.
- **A guitar demo song** is in the library ("RiffRind demo", every technique in 86 seconds): `GuitarSupport.AddSongs`,
  the way the keyboard's demo got there. A guitarist's first Songs screen has something to play.
- **"Amp + cab" sounds as it comes:** the built-in amp (Crunch) into the built-in cabinet, instead of two empty
  slots that wait for files which don't ship. (The decision the plan left open: the built-in sims, no file shipped.)
- **Empty places** have one look (`Gui.Empty`: an icon on a tile, what is missing, how to get some): no songs, no
  song matches, no instruments, no takes.

**Left out, with the reason**
- The pedalboard's empty line ("No pedals yet") stays a line: it sits on the board's cable, where a tile would hide
  the "+" it points at.
- The hints that assume a Real Tone Cable: package 5 (words).
- A bass's own demo: the demo is offered by the kind of instrument, and a bass plays what fits its four strings.

**Checked:** stills of the main menu (logo), the Songs screen with the demo, "Amp + cab" in the Studio, the recorder
without takes; build, format, tests.
**Not checked:** the window's icon (no still shows it); the demo played; "Amp + cab" heard; the empty Songs and Gear
pages (this machine has songs and a cable: only the takes' empty place was seen).

## Package 5: words (branch `fresh-eyes-5`)

**Done** (`Texts.cs`, `Strings.cs`; the code's own names, `Gear` and `Seat`, are unchanged)
- "Seat 1" is "Player 1" (its first row is "Profile"); "Gear" / "a gear" is "Instruments" / "an instrument" on the
  menu, the page, its questions and every hint that sends there.
- The main menu says "Audio is on · 2.7 ms buffer" instead of "48 kHz · 128 frames"; Settings says "buffer of 128
  samples (2.7 ms)" and "Buffer size"; "DSP load" is "Processor load".
- Counted sentences have one for one and one for many (`Strings.Counted`: "One file could not be imported" /
  "{n} files …") instead of "(s)": tones of a song, crackles, files that failed.
- "…" everywhere a sentence waits ("Loading…"), not "..." in some places.
- **Developer tools are a switch** (Settings → Details → "Show developer tools", off by default,
  `MachineSettings.DeveloperTools`): the pause menu's "Record a take for tuning the detection", and a C# plugin's
  timing line and thread selector on its pedal. A plugin that allocates or fails still says so to everyone, in plain
  words ("Uses memory while playing: may crackle").
- Words that were written in code are in the tables: the hint bar's key names, a plugin's two ways to run, a lesson's
  "{n} min".
- Hints no longer assume a Real Tone Cable where another input works as well.

**Left out, with the reason**
- The Details page's own lines stay English in code: it is the page to copy into a bug report, read by developers.
- The tuner's "cents", "Hz" and "(settling)": units, written every frame without allocating.
- What's New shows the changelog's Markdown as it is: it needs a small Markdown reader, not words.

**Checked:** stills of the main menu, Instruments, Settings, Details; build, format, tests, the texts-missing check.
**Not checked:** the developer switch flipped and the pause menu and a C# pedal looked at with it on and off; the
"one" sentences seen in the app.

## Package 6: leftovers and larger gestures (branch `fresh-eyes-6`)

**Done**
- **Undo on the pedalboard:** Ctrl+Z takes the last change to a tone back, Ctrl+Y or Ctrl+Shift+Z does it again
  (`ToneEditor.Undo` / `Redo`, 64 steps a tone; a knob's whole turn is one step). Removing a pedal no longer asks
  (package 1's question): it says "… removed. Ctrl+Z brings it back."
- **Files dropped on the window** (`Drops`, AppCore): a folder becomes a song folder, a song file is copied to the
  songs folder, a captured amp (`.nam`) to the amp models; anything else is said not to be taken. A WAV is not
  taken (a cabinet's IR or a song's music: both have their own place to choose a file).
- **Knobs:** Shift held turns a quarter as far (drag and wheel), a double-click sets the knob back to its default.
- **Dropdowns:** a drawn arrow (16 units, was a 6-pixel glyph), the chosen value ends at the arrow like every other
  row's value, and the open list's scrollbar can be grabbed; the wheel no longer springs back to the highlight.
- **Theme** is a dropdown, not "< RiffRind >".
- **Song sync** has the page header every screen has, its keys as caps in it, "Save and go back" as the primary
  button and "Remove the music" as a dangerous one.
- **Pause / practice:** Start and Restart side by side, the three ways out in one row: the menu fits a 720p window
  without scrolling.
- **Scanning songs** shows a progress line under "Scanning 60 / 888".
- **The text cursor** (I-beam) over text fields.

**Left out, with the reason**
- The wheel on sliders and closed dropdowns: on a page that scrolls, a wheel over a row would change a setting
  nobody meant to change. Shift and double-click on sliders: a slider does not know its default (the knobs do, from
  the effect's description); the settings' defaults would have to be passed row by row.
- Dragging pedals to reorder, right-click menus, screen transitions with "reduce motion": each is a mechanism of its
  own in the UI layer (a drag that carries a widget, a second popup kind, a frame that blends two screens) and none
  can be judged from stills. Not started rather than half done.
- The pedal's "‹ › Reset ✕" strip, the tuner's readout and strobe, the light variant's banner: looked at again, they
  need a design decision (where a pedal's tools live; what the tuner shows first), not a fix.
- A scan that is under way when a folder is dropped does not see the new folder; the next scan does (as with a
  folder added in Settings).
- A native (CLAP/VST3) plugin's own parameters are not part of undo: they live in the plugin, not in the chain.

**Checked:** `ToneEditorTests.A_change_is_taken_back_and_done_again`, `DropsTests` (3); stills of Settings (Display),
Songs while scanning, the sync screen, the pause menu; build, format, tests.
**Not checked:** everything a hand does here: a real drop, Ctrl+Z on the board with sound, Shift and double-click
on a knob, the list's scrollbar dragged, the I-beam.

## Package 7: imagery (branch `fresh-eyes-7`)

**Done**
- **Cover tiles** of songs without a cover take one of six colours by the artist's name (`Gui.Cover`; the strings'
  palette of the theme), so a library without pictures isn't a column of one grey square.
- **Screenshots** in `docs/screenshots` (menu, play, studio, lesson), made from the app with the built-in demo as
  the song, so no cover or title of somebody else's is in them; shown in the README and named in the AppStream
  metainfo (the software centres fetch them from `main`, so they appear there once this is merged).
- **README:** "over 130 lessons" (was 125), how each kind of install updates (was "Not yet").

**Left out, with the reason**
- Amp and cabinet faces, pedal enclosures, a backdrop behind the menu: `docs/ui-assets.md` lists the candidates, all
  unverified; nothing unverified is downloaded, and the user turned coloured scenery down once before. This needs
  the user to pick a direction (drawn in code, CC0 textures, or an artist).
- Pictures for the posture lessons ("Sitting with the guitar"): drawn art, the same decision.
- Sounds for results and menus: the user has not asked for sounds; Kenney's CC0 set is the candidate.
- A cover made from the song's own data (a waveform, the key's colour): an idea, not designed.

**Checked:** stills of the Songs list (the demo's tile is tinted) and the four screenshots looked at; build, format,
tests.
**Not checked:** the tiles on a library without covers (this one has covers for nearly every song); the README as
GitHub renders it.

## To check by hand (all packages)

Nothing in the seven packages was clicked, played or heard: the stills were taken with the pointer switched off.
In the order of a session; each line says what should happen.

**Start-up and the window**
- [ ] The main menu shows the cheese-pick logo left of "RIFFRIND"; the status reads "Audio is on · 2.7 ms buffer".
- [ ] The window's icon (taskbar, Alt+Tab) is the logo. On Wayland it comes from the desktop file, so look at a run
      from the build folder under X11 or at the Windows build if you want the new code path.
- [ ] Resize the window, quit, start again: it opens at that size. Maximize, quit, start: maximized. It cannot be
      made smaller than 800×450.
- [ ] Hover an icon button (the Studio's +, copy, star, bin; the window's buttons) for half a second: a tip names
      it. Moving the focus with the keys shows no tip.
- [ ] The mouse's Back button (the thumb button) goes back one screen, as Esc does.
- [ ] Drop a folder of songs on the window: a message says it is a song folder now, and its songs appear. Drop a
      single song file: it is copied to `~/Music/RiffRind/Songs`. Drop a `.nam`: it is offered in an amp model's
      pedal. Drop a `.txt`: a message says it is not taken.

**Who plays, Instruments**
- [ ] The card reads "PLAYER 1" with rows Profile / Instrument / Tone; the menu's third link reads "INSTRUMENTS".
- [ ] Instruments: the page, "Add an instrument" and the delete question no longer say "gear".

**Songs**
- [ ] While songs are read, a thin line under "Scanning n / 888" fills up.
- [ ] "RiffRind demo" is in the list and plays (it has no audio: the chart runs on a timer).
- [ ] Double-click a song: it starts. A single click only chooses it.
- [ ] Type nonsense into the search: "No song matches the search" with its tile and a hint, not one dim line.
- [ ] Songs without a cover have tiles of different colours (the demo's is one).
- [ ] Details of "Rock You Like A Hurricane" opens (it crashed before).
- [ ] Delete on a focused list that has a delete tool (takes, tones, profiles) asks as the bin does.

**Playing**
- [ ] The bar on top: the title, "Lead · tone: …" under it, the keys as caps on the right; the score is drawn once
      (on the highway; in the bar only when the view is too small for it).
- [ ] Click on the picture: the pause menu opens. Click on the thin progress line under the bar: the song jumps
      there (the line gets thicker under the pointer).
- [ ] Alt+Tab away while a song plays: it pauses. **Say if this annoys you** with a second monitor (reading a tab
      beside the game): it is one line to make it a setting or take it out.
- [ ] Play a song to its end: a result (percent, a word, notes, best streak, timing, techniques, your best before)
      and "Play again" as the main button. With two players: one result each.
- [ ] The pause menu fits the window without scrolling: Start beside Restart, then Tones / Tuner / "Record,
      details, settings" in one row.
- [ ] Pause menu → "Record, details, settings": "Record a take for tuning the detection" is gone. Settings → Details
      → "Show developer tools" brings it back.
- [ ] The dashed outlines of a scale or an arpeggio sit on their strings, at every fret and behind the nut (they hung
      below them). A note that lands now covers its outline instead of lying behind it. In a scale lesson the degree
      in the outline gives way to the finger's number.

**Learn**
- [ ] A lesson has the page header with a back button; the steps' strip is under it.
- [ ] "Holding the guitar and pick", steps 2 and 3: the ghost hands stand still beside the words (the pick on the
      low string; four fingers from the 5th fret). Look at them with a bass and left-handed if you have the gear set
      up: I only saw a right-handed guitar.
- [ ] As a keyboard player, guitar lessons say "This lesson is for another instrument", not "isn't written yet".
- [ ] The lesson list still shows "8 min" at the right of each row.

**Studio**
- [ ] "Amp + cab" sounds as it comes (the built-in amp on Crunch into the 4x12): **listen**, I could not.
- [ ] Turn a knob, add a pedal, remove one: Ctrl+Z takes each back (a whole turn of a knob is one step), Ctrl+Y does
      it again. Removing a pedal no longer asks; a message says Ctrl+Z brings it back. Listen that the sound follows
      an undo.
- [ ] Hold Shift while dragging a knob or turning the wheel over it: a quarter of the travel. Double-click a knob:
      back to its default.
- [ ] Recorder page: the hint bar no longer says "grab a knob"; with no takes, "No takes yet" with its tile.
- [ ] A C# plugin's pedal shows its timing line and "Runs" selector only with the developer tools on.

**Tuner, setup, settings**
- [ ] Tuning editor: change a string, press Esc: it asks before throwing the change away.
- [ ] Set-up check (Tuner → set-up check): the strings are a table; play one open and at the 12th fret and the row
      reads "+2.0 cents · fine" or which way the saddle goes.
- [ ] Settings → Audio → "Measure the latency": the three tests are rows with "Start"; each starts its test. "By
      hand" has the two sliders and "Back to 0 ms".
- [ ] Instruments → "Calibrate it to this guitar": a row that says "Not measured yet" / "Measured" with "Start" /
      "Measure again"; the run itself is as before.
- [ ] Settings → Display → Theme is a dropdown. Open a long dropdown (Output, a tuning): the arrow is a drawn
      chevron, the value sits at the arrow, the wheel scrolls the list and the bar at its right can be dragged.
- [ ] The pointer becomes an I-beam over a text field (the search, a name).
- [ ] Song sync (a song without audio → "Add music", or "Music and sync"): the header with the keys as caps; "Save and go back" is the main button.

**Words** (a read-through, not a test)
- [ ] Settings → Audio: "Buffer size", "buffer of 128 samples (2.7 ms)"; the Studio's "Processor load".
- [ ] One crackle reads "One crackle since the audio started."; several read "{n} crackles …".
