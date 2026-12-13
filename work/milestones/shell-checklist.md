# What to check: A4, A5, A6

Branches `a4-guitar-nav` → `a5-first-run` → `a6-song-tones` are stacked; checking out `a6-song-tones` has all
three. Nothing in them has run with audio or a live guitar. Cable plugged in.

`dotnet run --project src/RiffRind.App` (the native engine was republished; `--in-process` uses the other one).

## 0. Nothing broke (5 minutes)

- [ ] The app starts on the main menu with your devices; audio runs; the guitar sounds as before.
- [ ] Songs → a song → it plays in sync; Esc → Resume; Esc → Leave.
- [ ] F1: Audio, record a short take. Tone screen: turn a knob, add and remove a block, load a preset.
- [ ] Settings: change the buffer size; the audio restarts once.

## 1. Chain switching (A6, engine)

- [ ] Tone screen: hold a chord and load different presets, add and remove blocks, reorder: no click or pop,
      only a very short dip. Is the dip audible as a gap? (If yes: tell me, the fade times are one constant.)
- [ ] Turning knobs and bypassing blocks sound as before (they don't go through the switch).
- [ ] A preset with an amp model and one with a different model: does switching between them stall the picture?
- [ ] A CLAP or VST3 plugin in the chain still loads, shows its editor and keeps its state.

## 2. Song tones (A6)

- [ ] Play the Scorpions chart: a toast says a tone has no preset. Pause → "Tones of this song" → choose a preset
      for "Dist" → Back → Resume: the preset plays; the bar shows "Dist" in blue.
- [ ] Leave the song: your own tone is back in the menus, and unchanged on the Tone screen.
- [ ] Choose "My own tone" again: the song plays with your tone.
- [ ] Save a preset called exactly like a chart's tone: it is used without choosing.
- [ ] A CDLC with several tone changes, if you have one: each switch lands on the change, without a click; the
      song's backing audio doesn't dip.
- [ ] A Guitar Pro song: no "Tones" entry in the pause menu.

## 3. Guitar navigation (A4)

- [ ] The hint bar shows coloured string chips (A D = move, G B = change, high E = select, low E = back).
- [ ] Guitar only: main menu → Songs → down/up through the list → high E plays.
- [ ] Pause with Esc, then the pause menu with the guitar: high E resumes, low E resumes too (back).
- [ ] Settings: G/B change a choice; high E on a slider, A/D change it, high E ends it.
- [ ] Nothing is pressed while a song plays.
- [ ] Noodle on a menu for a minute: how many presses you didn't mean? (Open strings in a riff press; so does a
      note fretted at an open string's pitch.)
- [ ] Down, down, down quickly on one string: are presses dropped?
- [ ] Settings → Display → "Navigate with the guitar" off: plucks do nothing, the chips go away.

## 4. First-run setup (A5)

Run it from Settings → "Run the setup again", and once from scratch:
`dotnet run --project src/RiffRind.App -- --config /tmp/riffrind-fresh` (a new folder: your real settings stay).

- [ ] A fresh folder starts in the setup; your real configuration does not.
- [ ] Step 1: choose output and input, turn the audio on; the level meter moves; Next.
- [ ] Step 2, strumming: sound test counts to 16 and reports a number; picture test (blocks fall) likewise; the
      check shows clicks landing with the blocks. Plucks press no buttons during a test.
- [ ] Step 2, "The Space key": Space counts taps and does not press the Stop button; Esc stops the test.
- [ ] Step 3: mute, then each string open and at fret 5; wrong notes are named; Skip works; Save; the guitar
      appears in F1 → Calibration.
- [ ] Step 4: your song folder and "Rocksmith keys: found"; add a folder by typing its path; Rescan; Finish.
- [ ] F1 → Calibration still works as before (it now shares its logic with the setup).
- [ ] Esc on the first step leaves the setup; it does not come back on the next start.

## 5. The player's screens (A7)

Without pressing F1 once:

- [ ] Main menu → Tone: your chain is there, the DSP meter moves.
- [ ] Select a block, Enter: the focus moves into its controls; Esc goes back to the chain, Esc again leaves.
- [ ] Sliders by mouse and by Left/Right change the sound at once; a frequency slider (EQ, wah) moves evenly.
- [ ] On/off, Move up, Move down, Remove, Back to defaults.
- [ ] Add an effect: search, pick; it appears last and is selected. A CLAP/VST3 plugin and a C# plugin are in the
      same list.
- [ ] An amp block: "Amp model" lists your models; a path pasted into the search (Ctrl+V) offers "Use this file".
      The same for a cabinet IR.
- [ ] A CLAP/VST3 block: its window opens and closes, its parameters move, its state survives a restart.
- [ ] Load a preset; type a name, Save preset; it is in the list under "Yours"; Delete preset.
- [ ] You can play freely on the Tone screen: plucks press nothing.
- [ ] Main menu → Tuner: the note, the needle and the strobe follow the string; the string's mark lights up; the
      output is muted while tuning (and back when you leave).
- [ ] Choose a string button: only that string is tuned to; choose it again for automatic.
- [ ] Tuning: pick Drop D from the list. New tuning: make one, save, edit, delete.
- [ ] Chromatic, reference A.
- [ ] Pause menu → Tuner during a song, back, Resume: the song goes on and is not muted.
- [ ] Main menu → Record: start, play, leave the screen (the menu says a take is running), come back, stop; the
      files are in the folder and sound right. Change the folder and the mode.
- [ ] Settings → "Measure the latency of this output": the tests work as in the setup; the two sliders move the
      offsets by hand.
- [ ] Settings → Guitars: calibrate one under another name, switch between them, delete one.
- [ ] Settings → Song folders: add one, remove it again.
- [ ] Settings → "Scan for plugins again", "Open the C# plugins folder", "Look for devices again".
- [ ] F1 still opens the developer tools; a take started in one UI shows as running in the other.

## 6. Without the developer window (P1)

F1 does nothing any more (sections 0–5 mention it: skip those lines). See [P1-polish.md](P1-polish.md).

- [ ] Pause → Position: Left/Right and the mouse move through the song; the highway behind the menu follows;
      Resume plays from there, in sync.
- [ ] Pause → Song volume (songs with audio). Pause → Restart starts the score again.
- [ ] After a few notes, the pause menu shows notes, percent, timing and techniques.
- [ ] Pause → "Record a take for tuning the detection" → Resume: the bar shows "REC take"; pause → stop: a toast
      names the file, and `tools/RiffRind.Takes` reads it. Leaving the song stops a running take too.
- [ ] Settings → Players → Add a player: the audio rows are now player 2's; choose its input; both guitars sound.
      "Remove the last player" goes back to one. (Needs a second input device.)
- [ ] Settings → Details: the engine's figures move, "Count again" resets the crackles; a broken song file and a
      plugin that fails to scan are listed with the reason.
- [ ] Provoke crackles (buffer 32 or 64): Settings offers "switch the buffer to ..." after three within ten seconds.
- [ ] Settings → latency: "Back to 0 ms".
- [ ] Songs → Details, and Pause → "About this song": sections, parts, techniques; Up/Down scroll; Esc goes back
      (to the paused song, which resumes where it was).

## 7. Music for a chart without audio (P1)

See [song-audio.md](../../docs/song-audio.md). Needs a tab (Guitar Pro) and the song's recording as MP3, M4A, Ogg or WAV.

- [ ] Songs → a song without audio → **Add music**: the list shows the audio files, the fitting name first; a
      pasted path works too.
- [ ] After choosing: the waveform appears, "Auto syncing" runs, then a toast says it synced (or that the recording
      doesn't seem to be this chart, for a wrong file).
- [ ] Play: **the notes on the highway reach the line as they sound, and the metronome's clicks fall on the music's
      beats**, at the start, in the middle and at the end. "Part" switches the part shown.
- [ ] What moves = Everything, then , and . while it plays: the whole chart moves 5 ms at a time (Shift: 50 ms).
- [ ] What moves = From this bar on: drag the waveform at a later bar; the bars before it don't move.
- [ ] What moves = Only this bar: the slider moves the bar line, its neighbours stay; "Remove point at bar N"
      undoes it.
- [ ] "Remove all points", then "Part's first note is here" at the shown part's first note: the whole chart moves
      there (also for a part that comes in later than the others).
- [ ] Esc saves; the song list now says nothing about "no audio", the button reads **Music and sync**, and Play
      plays the chart to the music, in sync, with detection.
- [ ] A recording in another tuning (a semitone down): the screen says so; with the guitar tuned to the record,
      notes are detected.
- [ ] Seek around in such a song while playing (Left/Right, the pause menu's position): it stays in sync (MP3).
- [ ] "Remove the music from this song" → Esc: the song is back on its timer, the file next to the chart is gone.

## 8. Known and left open

- Pausing with the guitar has no gesture.
- The Tone and Tuner screens can't be left with the guitar (plucks press nothing there); keyboard or mouse.
- A song can't be previewed from the list (the developer Songs tab could).
- Windows is still unverified (PLAN §9c); it comes with packaging, after M10.
