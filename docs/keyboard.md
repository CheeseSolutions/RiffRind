# Keyboard, first round (K1 to K4)

Status: **merged into `main` (2026-12-01, at the user's request: "ok for now"). Checked in stills, listings, tests and measurements only:
nothing was heard, and nobody has played it** (not on the computer's keys either: the app was run and screenshot,
no key was pressed by hand). Asked for and planned with the user: there is no MIDI keyboard yet, so everything around
the device was built, with the computer's keyboard as a stand-in that a MIDI port replaces.
Decisions: the sound is made in the engine ([ADR 0023](adr/0023-note-sources.md), measured in
[S8](spikes/S8-note-source.md)); songs are a demo made in code and MIDI files; the view is a lane like the highway.

## What there is

- A **keyboard is an instrument** (`Instrument.Keyboard`, `InstrumentKind.Keyboard`) and a gear can be one. It has
  a note device instead of an audio input, and a size (25 to 88 keys).
- The **computer's keys play it**: two rows of keys, the tracker layout.
- It **sounds**: a built-in electric piano in the engine, through the seat's tone like a guitar.
- It is **judged**: playing a song, practice, wait mode, score and progress work as for a guitar, from the key
  events instead of from listening.
- It has **views**: the keyboard across the now line, a bar per note coming down its key's lane; or the
  music on a grand staff (sheet music) scrolling past a now line; or the staff as a strip over the lanes.
- **Songs**: "Keyboard demo" in the song list (when a gear is a keyboard), and `.mid` / `.midi` files in the song
  folders. A keyboard can also play any other part by its pitches (a guitar's lead shown on keys).

To try it: Gear → Add a gear → Instrument: Keyboard. Then Songs → Keyboard demo → Play or Practice.

A keyboard gear adds no player by itself: a player chooses it as their instrument on the main menu (or Gear →
"Played by"), like any gear (docs/flows.md, "Who plays").

The window asks for typed characters only while a text field is edited (`GameWindow.TextInput`). It used to ask
always; an input method that listens can keep held letters to itself, which is the suspected cause of the user's
report (2026-12-01) that some of the rows' keys didn't hold. **Not reproduced here**: with scripted key events
(`RIFFRIND_KEYS=hold:W,hold:Z,...`, a key by its place, kept down) every key holds.

## The computer's keys

```
 upper row:   2 3   5 6 7   9 0          black keys
             Q W E R T Y U I O P         C4 ... E5
 lower row:   S D   G H J   L ;          black keys
             Z X C V B N M , . /         C3 ... E4
```

`[` and `]` move both rows an octave down and up (C0 to C7 for the lowest key). Shift plays softly (velocity 48
instead of 96; there is no way to play harder or softer otherwise). The keys count by their place on the keyboard
(scancodes), so the layout is the same on QWERTZ or AZERTY; the letters drawn are a US keyboard's.

They are notes only while something is played (the Play screen, a lesson's try, the setup's keyboard step, a
keyboard's page on the Gear screen) and no text field has the focus; in the menus they are letters. While they are
notes, the Play screen's `V` shortcut is a note too (the view is then chosen in Profiles or on the Look page); Space, Esc, the arrows,
`-` and `=` work as before. Holding a key doesn't repeat it. When the capture ends, every held note is let go.

## How it is built

```
INoteDevice (App: PcKeyboard; later a MIDI port)
      │ NoteEvent(pitch, velocity, monotonic ns)      RiffRind.Music
      ▼
NoteInput of the seat (AppCore/Keyboard)
      ├─► the engine's note source (at once, from the device's thread)  → KeysVoice → the seat's chain
      └─► a ring drained by the UI thread each frame
              ├─► KeyState (which keys are down: the view, the gear page)
              └─► KeyEventJudge (INoteJudge) → PlayDetection → NoteResults
```

| Layer | What | Where |
|---|---|---|
| Music | `NoteEvent`, `INoteSink`; `KeyLayout` (black and white keys, a key's place and width: one source for the view and the flat pictures) | `Music`, `Music/Keyboard` |
| Songs | `KeyboardPart` (`KeyboardNote`: time, length, pitch, velocity, hand), `PartRole.Keys` | `Songs/Keyboard` |
| Charts | `KeyboardDemo` (seven passages, 50 s); a keyboard part gets the plain `Chart` | `Charts/Keyboard` |
| Play | `KeyEventJudge`, `INoteFeed`, `KeyState` | `Play/Keyboard` |
| Dsp, Synth | `KeysVoice`; `KeyboardSynth` (a part through the same voice, offline) | `Dsp/Instruments`, `Synth/Keyboard` |
| Engine | Generated inputs, note sources (ABI 12) | ADR 0023 |
| Views | `KeyboardView`, `KeyboardViewOptions`; shared with the highway: `NoteLook`, `ViewPalette` (was `ViewColors`), `ViewTexts`, `ChartHud`, `LaneCamera` | `Views/Keyboard`, `Views` |
| AppCore | `INoteDevice`, `NoteInput`, `NoteInputs`, `KeyboardSupport`, `Gear.Keys` / `Gear.Keyboard`, `ViewSettings.Keyboard`, built-in songs | `AppCore/Keyboard`, `Instruments`, `Settings` |
| Learn | `KeyboardContext`, `KeyboardChartBuilder` (so lessons can be written; none are) | `Learn/Keyboard` |
| App | `PcKeyboard`, `KeyboardViewsPanel`, `KeyboardGearSection`, `KeyboardSetupStep`, `KeysFigure`, `KeyboardPalette` (Ui) | `App/Keyboard`, `App/Panels/Keyboard`, `Ui/Keyboard` |
| Formats | `Formats.Midi`: `MidiFile` (moved from the Rock Band format, now shared), `MidiImporter`, `MidiFormat` | |

Who asks what kind of instrument it is stays as ADR 0019 has it: `ChartFactory`, `PartSynth`, AppCore's
`Instruments`, the App's `InstrumentUi`. New in those tables: `InstrumentSupport.ListenedTo` (a guitar is heard on
an audio input, a keyboard reports its notes) and `InstrumentUi.ViewsFor` (a keyboard's player sees any part on
keys).

### Replacing the computer's keys with a MIDI keyboard

`PcKeyboard` is the only class that knows what a computer key is. A MIDI port needs:

1. A class implementing `INoteDevice` (`Id`, `Label`, `Start(INoteSink)`, `Stop()`) that calls
   `sink.Send(NoteEvent.Down(pitch, velocity, timeNs))` and `NoteEvent.Up(...)` from its own thread, with
   `Monotonic.NowNs` (or the driver's timestamp on that clock) as the time. One thread at a time per device.
2. `app.Notes.Add(device)` when the port appears and `app.Notes.Remove(id)` when it goes. The Gear screen's
   "Played on" lists whatever is added; a gear keeps its device's id.

Nothing else changes: the sound, the judge, the view and the settings see `NoteEvent`s. A MIDI device doesn't need
the capture rule of the computer's keys (it has no letters to give back), so it plays in the menus too.

### Judging (`KeyEventJudge`)

- In time: a key that goes down within ±100 ms of a group (`NoteVerifier.TimingReach`, the audio judge's own
  figure) and has that group's pitch plays that note, with its timing error. A group's notes that weren't played
  when its window ends are misses. A key that belongs to no group nearby is ignored (it costs nothing: as with the
  guitar, extra notes aren't punished in time).
- Holds: a key must be down until the hold's end, give or take 80 ms.
- Wait mode: every key down is an attack compared with the next group. A chord is whole when its keys went down
  within 60 ms of each other; a wrong key among them makes it a wrong attack.
- Takes (recordings to replay through the judge) are not recorded: an event take format comes with MIDI.

### The sound (`KeysVoice`)

Two sine operators (the second modulates the first, more at the attack and with a harder stroke) and a short tine
at 13 times the pitch. Notes decay by themselves (5 s low, 0.9 s high, to 1/e); a key let go damps its note in
70 ms. 32 notes; the oldest makes room. One full-force note peaks at about 0.15, ten at once stay under full scale
(0.95 measured). Deterministic, so its tests compare samples. A keyboard gear plays through the default tone like any
gear, which is a guitar's clean chain: choose or make a tone without an amp for it (not done by default).

### The view (`KeyboardView`)

- The keys the part uses, in whole octaves (at least two), plus the stretch the computer's rows reach when played
  on them. The camera goes as close as shows every key; a long keyboard gets narrower keys, and from further away
  the lanes are as much longer and the notes as much faster, so the picture reads the same (61 and 88 keys were
  looked at).
- A bar per note, as long as it is held, in the colour of its hand (left orange, right blue, none green; soft
  notes paler), with a bright edge at its attack. Black keys' lanes are darker; a line runs between B and C.
- Keys held by the player go down and turn yellow, the more the harder they were struck; keys a sounding note wants
  are tinted in the note's colour.
- Verdicts as on the highway (the same `NoteLook`): a green burst, a red flash, missed notes grey, the word and the
  timing over the keyboard. Wait mode lights the key and the lane of the note to play and pulses while the song
  stands.
- Octave names on the Cs; the computer key's letter on each key it plays (`ViewSettings.Keyboard`, no screen for
  the two switches yet).
- The HUD (section, key, passage, score) is `ChartHud`, shared with the highway.

Stills: `tools/RiffRind.Shots [folder] --only keys` (the demo's passages, judged, keys held, waiting, notes hidden,
88 keys, each also as a staff, `staff-*.png`, and the staff as a strip; `keys.html`), and
`--only keys --song <file> [--track <name>] --at 3,12.5 [--staff]` for a song.

### The staff (`StaffView`, 2026-12-08)

Asked for by the user ("the guitar has multiple views but the piano only has the note highway"); decided with them:
a **scrolling** grand staff (no pages), **V** steps Lanes → Staff → Staff + lanes, **real glyphs** from a SMuFL
music font (Bravura, SIL OFL, `third_party/fonts`). Profiles has "Keyboard view"; the keyboard's Look page has the
view and the staff's speed, with the preview drawn as chosen (`KeyboardViewSettings.Mode`, `StaffSpeed`).

- **What is written where** (`Charts/Keyboard/KeyStaves`, built once per chart): the right hand's notes on the
  treble staff, the left hand's on the bass staff (`KeyHands`: the source's hands where it has them, else the
  planned split). Each note is spelled in the key of its bar (`ChartTheory.KeyAt`, `Harmony.SpellingOf`) and gets
  the accidental the bar needs (`Music.Notation.BarAccidentals`: the key signature, then what the bar wrote before
  on that line or space). Each staff's rhythm is `Rhythm.Build` on its own notes: the rule the technical tab uses.
- **The rules of the staff** are in `Music/Notation/Staff`: a note's step and place (middle C is the ledger line
  under the treble staff and over the bass staff), the clefs' lines, the order and places of a key signature's
  sharps and flats. One table of letters for the whole of Music: `Spelling` (`Harmony` and `Notes` use it).
- **Drawn** (`Views/Keyboard/StaffView`): five lines per staff, the brace, clefs, key and time signature in the
  gutter (as they are at the now line); bar lines (a little ahead of their downbeat, so a note on the beat stands
  after it), bar numbers, a new key or time signature before the bar line where it starts; noteheads by value,
  ledger lines, accidentals (side by side in a chord when they would touch), dots, stems (down from the middle line
  up), flags, level beams per beat (`Onset.BeamsWith`, shared with the tab), rests. Section names and the source's
  chord names over the staff. Notes are in their hand's colour; verdicts and the note to play as on the tab
  (`NoteLook`). The time axis is the tab's (`Views/ScrollAxis`).
- **The font**: the atlas bakes the SMuFL codepoints from Bravura by their em (`Font.MusicEm`; a staff is one em
  high), `TextBatch.Music` draws one with its pen on the staff line it belongs to. The 2D UI draws no music.

**Not yet** (the first round):
- No ties: a note held over a bar line is cut at it (as on the technical tab); tied notes of a guitar part are
  written once.
- Note values are read off the beat grid from the seconds, not from the file: Guitar Pro and MusicXML values, tuplets,
  rests between notes and voices are dropped by the importers. A note lasts until the next one on its staff, so a
  rest inside a bar shows as a longer note.
- One voice per staff; the stems of a chord go one way.
- No pedal marks, dynamics, articulations or fingerings on the staff; no clef changes (a high left hand is written
  with ledger lines on the bass staff).
- A note an octave or more off the staff has ledger lines, no 8va.
- On the computer's keys, V is a note (the lower row's V): the view is chosen in Profiles or on the Look page.

### MIDI files (`Formats.Midi`)

- `.mid` and `.midi` in the song folders; a song folder's `notes.mid` stays a Rock Band chart.
- A voice is one channel of one track. Voices that play a keyboard (General MIDI pianos 0 to 7, organs 16 to 20)
  become parts. Exactly two voices of the same instrument are one part with two hands: the one named right / RH /
  treble (or else the higher one) is the right hand.
- A file that names no instrument is taken as a piano piece. A file with instruments but no keyboard offers every
  pitched voice as a part (with a note in the import details). Drums (channel 10) are left out.
- Tempo changes and time signatures give the beats; markers give the sections. No audio: the chart runs on a
  timer, and "Add music" can attach a recording as for any chart.
- Tried with one real file (Mutopia's Bach prelude in C: 549 notes, the hands found, key read as C major) and
  with files written in the tests (format 0 and 1, tempo and signature changes, running status).

`tools/RiffRind.Takes --keys <file|demo> [part] [--wav <file> --from s --to s]` lists a song's keyboard parts and
plays one on the built-in keys into a WAV.

## Measured and checked

- Tests: 13 for the judge, the key layout, 10 for the voice, note sources and generated inputs in the kernel
  (including "nothing allocates"), the gear, seating, note routing, the built-in song, the MIDI importer (8), a
  keyboard part judged end to end through `PlayDetection`. All tests of the solution pass.
- The guitar is unchanged by the shared view pieces: against a capture of the commit before
  (`~/.cache/riffrind/string-forces/after`), the song dump, effect hashes, synth WAV, fingering and theory listings
  are byte-identical and all highway stills are within tolerance. 56 lesson screenshots differ in one thing, a
  button's focus ring: they match the older capture (`before`), so the mouse was moving during the one compared
  against.
- S8: an event sounds within one block (native engine: 0.64 ms median at 64 frames, 1.46 ms at 128).
- The app ran on the native engine with a keyboard seat and the Real Tone Cable side by side (muted): both inputs
  connected, no late callbacks. WASAPI shared mode under Wine ran with only a generated input.

## Deviations from the plan

- `machine.json` stays at version 5 (the plan said 6): the new fields default, and a new version would have thrown
  away the gears.
- A seat is not limited to its instrument's parts: a keyboard can play any part by pitch, and starts on the Keys
  part. The song list's "playable as set up" filter keeps to keyboard parts.
- `PcKeyboard` and the flat keyboard picture live in the App (AppCore doesn't see the window's keys, Ui doesn't see
  Music).
- `Takes --keys --script` (scripted events through the judge) was not built; an end-to-end test does it instead.
- The view's key range is fixed per chart; it doesn't widen to keys pressed outside it.
- Stills went into a branch of `Shots` (`KeyStills`) instead of generalizing its catalog.

## Open

- **By hand and by ear**: everything. The feel of the two rows, the voice, its level against a guitar's tone, the
  view in motion, wait mode on keys.
- The computer's keys are read once a frame (the window's event loop), so a note waits up to a frame; a MIDI device
  won't.
- No MIDI devices; no sustain pedal or controllers; no instrument plugins.
- Hands and fingering: built and merged 2026-12-03, seen by the user in two songs ([keyboard-hands.md](keyboard-hands.md), its section 7 for what is open). No keyboard lessons (the context and builder exist); the Learn index skips
  keyboard parts.
- A keyboard seat on the screens made for guitars: the tuner says there is nothing to tune; the setup's latency
  test "with the guitar" still offers itself. (Look has a keyboard page since the keyboard hands; V steps the
  keyboard's own views since the staff.)
- No default tone for keys; DI recordings of a keyboard seat are silent (the processed file has the sound).
- Importers: Rock Band's `REAL_KEYS` (piano staves in Guitar Pro and MusicXML are read since the keyboard hands).
- Two keyboards on one computer keyboard: the device plays into the first seat that names it.
