# P5: playing for real, the pause menu, a song page that teaches

Plan, 2026-12-16. From the user's hand check of `P4-fresh-eyes.md`. All four packages are
merged (#32 to #35) and released in 0.4.0; their lists to check by hand are open.

What the user said, in short:
1. Song details is a parameter dump. Sections should be a real list, open practice, and lead to lessons.
2. The streak doesn't move on a skip, which is fair, but then skipping makes no sense in play mode.
3. The end summary adds up what was played through and leaves out what was skipped.
4. Pausing when the window loses focus: a setting, on by default.
5. The pause menu's "Record, details, settings" hides three buttons that would fit. Organize instead of hiding.

## What is there now (code read, stills of 2026-12-16)

- **Seeking in play mode** has four ways in: Left / Right (`PlayRun.Step`), a click on the progress line
  (`PlayScreen`), the pause menu's position slider, and `--seek`. A jump forward leaves the score as it is. A jump
  back forgets the notes' verdicts (`NoteResults.ResetFrom`) but not the counters, so replayed notes are **counted
  twice** in hits, streak and the summary.
- **A pause loses notes:** verdicts come 0.1 to 0.25 s after the note, and a pause drops what is still waiting
  (`PlayDetection.Restart`). Read in the code, not measured.
- **The pause menu:** three rows open under "More" in a panel that has about a row free in practice and more in play.
- **The details screen** lists raw enum names ("LinkNext 56, Ignore 1" are bookkeeping, not techniques), and shows
  nothing at all for a keyboard part.
- **Most of what a better page needs exists:** `SongFacts` has, per section, the chords, progression, scales, key,
  technique counts and notes per second; `Links` says for about 85 lessons what to look for in a song;
  `PracticeStart` opens practice on a section; `ProgressStore` keeps the best per section.

## Package 1: play is a performance, practice is for moving around

**No seeking in play mode.** One rule in `PlayRun` (`CanSeek`), asked by the keys, the progress line and
the pause menu:

| | Seek | Score |
|---|---|---|
| Play, someone has an instrument | no | the whole song, once |
| Play, nobody has an instrument (watching) | yes | none |
| Practice | yes, inside the stretch | per round |

- The progress line stays as a display; the "Left / Right" hint goes where the keys do nothing.
- **"Practice from here"** in the pause menu takes the place of seeking: it opens practice on the section the song is in.
- **The summary is then right by construction:** every note of the part is judged once. It gains the **sections**,
  as the strip practice already uses, coloured by how each went, and one button: "Practice the weakest: Solo 3".
- A pause no longer loses the notes just before it: they are judged before the detection stops.
- In practice, the menu's score line says how **this round** goes, instead of adding up all rounds.
- **Pause when the window loses focus**: a toggle in Settings → Display, on by default, for practice too.

Not chosen: a streak that survives seeking. It needs rules for what a skipped note is worth, and a score that can be
put together from the easy parts means little next to "best before".

**Done (2026-12-16).** `PlayRun.CanSeek`, `Seek`, `Resume`, `Again`; `PlayDetection.JudgeOnce`; `SectionResult`
(also what `ProgressStore` records with, one count instead of two); `Gui.SectionBar`.
- A run goes on 1.5 s before where it was paused: time to get ready, and the notes the pause cut off are judged then.
- Tested: a run with three pauses, each just after a note, judges every note once (it fails without `JudgeOnce`);
  sections and the weakest one. Seen in stills with a real cable: the pause menu without a position, a resume going
  back, "Practice from here" opening on its section. The summary was seen with a made-up score.
- `CanSeek` itself has no test: `PlayRun` needs the whole `AppHost`.
- Found on the way: a song opened by a screen that is leaving was closed again by it (`ScreenStack.Changing`).
- Notes whose verdicts are still due when the song ends (the last quarter of a second) are not judged.

To check by hand:
- [ ] Play with an instrument: Left / Right and a click on the progress line do nothing; the bar doesn't offer them.
- [ ] Pause in the middle of a run and resume: the song starts a moment earlier; streak and score go on, nothing is
      counted twice.
- [ ] Pause → "Practice from here": practice opens on that section, with the same part.
- [ ] Play a song to its end: all its notes are in the summary, the sections are coloured, "Practice the weakest" opens
      that section. Play again starts with an empty score.
- [ ] Without an instrument: seeking works as before.
- [ ] Practice: the menu's line is about this round; a second round starts it over.
- [ ] Settings → Display → "Pause the song when I switch to another window": off, the song plays on.

## Package 2: the pause menu

Everything visible, grouped by what it is about, no "More" and no scrolling at 1280x720 (checked with a still, in
practice mode, the fullest one).

```
+--------------------------------------------------------------+
|                           PAUSED                             |
|      Rock You Like A Hurricane · Lead      1:38 / 4:26       |
|  [====== the song's sections, where it is, how it went ====] |
|  412 / 455 hit (91 %) · +6 ms · techniques 31 / 38           |
|                                                              |
|  [          RESUME          ]  [ Restart ] [ Practice here ] |
|                                                              |
|  THIS SONG                     SOUND AND APP                 |
|  (i) Tones              >      Song volume   ------o-- 0 dB  |
|  (i) Song page          >      (i) Tuner              >      |
|  (i) Record what I play [off]  (i) Settings           >      |
|                                                              |
|  [ Leave the song ]                                          |
+--------------------------------------------------------------+
```

- Practice has the same shape: the strip gets its two handles, and Repeat, Speed, Faster, Wait and Position sit in two
  columns between the strip and "Start".
- Record is a switch with its state, not a button whose words change. The detection take stays, only with the
  developer tools on.
- Uses `BeginGroup`, `LinkRow` and the icons that exist; new is only a panel with two columns.

**Done (2026-12-16).** `PauseScreen` as sketched, without the icons (a group's rows have none anywhere else) and with
"Practice from here" naming its section; `Gui.BeginColumn` / `EndColumns`. "About this song" keeps its name until
package 3 makes it the song page. The panel is as high as what is in it. The strip is marked with how each section
went so far; with several players it is unmarked, since one strip can't say it for all. Seen in stills at 1280x720,
with a made-up score: paused, at the end and in practice, all without scrolling. The detection take's row
(developer tools) fits by its numbers and was not seen.

To check by hand:
- [ ] The menu with the arrow keys: every row can be reached, Left / Right cross between the two groups.
- [ ] Record: the switch goes on, the toast comes, off saves the files; leaving and coming back shows it as it is.
- [ ] Practice: changing the stretch, Repeat, Speed, Position and "Whole song" do what they did.
- [ ] Two players: both score lines, the strip without marks.
- [ ] No jump when the menu opens (its height is known from the second frame on).

## Package 3: the song page

Replaces the details list. It opens from the Songs screen and from the pause menu.

```
+ < ROCK YOU LIKE A HURRICANE ---------------------------------+
| [cover]  Scorpions · Love At First Sting (1984)              |
|          LENGTH 4:26  TEMPO 99-132  KEY E minor  Standard    |
|          Part [ Lead v ]                  [ PLAY ] [Practice]|
|--------------------------------------------------------------|
|  SECTIONS                    |  VERSE 2  · 1:38 - 1:53       |
|  Intro     0:21   E5         |  best 84 %   3.9 notes a sec  |
|  Solo 1    0:29   E m pent.  |  [ PRACTICE THIS ]  [ Listen ]|
|  Verse 1   1:02   C5 E5 D5   |                               |
| >Verse 2   1:38   E5 E7sus4  |  CHORDS  [E5][E7sus4][D5][D/E]|
|  Chorus 2  2:11   A5 C5 D5   |  PROGRESSION  i5 VII5 ...   > |
|  Solo 3    2:41   bends 12   |  SCALE  E minor pentatonic  > |
|  ...                         |  Palm muting      24 notes  > |
|                              |  Pinch harmonics   3 notes  > |
+--------------------------------------------------------------+
```

- **The list:** one row per section, numbered when the name repeats, with its time, the one thing it is about, and the
  colour of the player's best there. "No guitar" stretches are dim and can't be chosen.
- **The panel:** what is in the chosen section, in words ("Pinch harmonics", not `PinchHarmonic`), bookkeeping left out.
- **Practice this** opens practice on that section. **Listen** plays it (the preview player, from the section's start).
- Chords are drawn as boxes with the song's own fingering.
- The part chooser starts at the part the player plays. A keyboard part shows its chords, scales and key.
- What the list says now and nobody needs (difficulty levels, chord shapes, file name) goes to a "File" line at the end.

**Done (2026-12-16).** `SongOutline` (AppCore: what each section holds, no words), `SongPageScreen` in place of the
details screen, `SongPreview` for one section, `ShellContext.Practice` shared with the pause menu. Differences from the
sketch: the ways in and the part stand at the top right; a section without notes is dim and says "This part rests
here" instead of being skipped by the arrow keys; difficulty levels and shape counts are gone, the line at the foot has
the format, the file and the notes.
- Found on the way: a button whose words change lost the keyboard's focus ("Listen" / "Stop", and the recorder, the
  plugin editor, the setup steps and the sync screen, whose code believed it didn't). `###` in a label now fixes its id.
- Seen in stills, with keys pressed: from the song list's last song and from the pause menu (opens on the section the
  song is in), "Practice this" from both, "Listen" turning into "Stop", a keyboard part. Not heard, not clicked.
- Until package 4 makes the rows links, the arrow keys can't scroll the right panel (the wheel and the bar do).

To check by hand:
- [ ] Songs → a song → "Sections, chords, techniques": walk the list, Enter goes into the panel.
- [ ] Listen: it plays that section from its first note to its end, stops by itself, and on leaving the page.
- [ ] Practice this, then leave the song: back on the page, the section's best is new.
- [ ] Another part in the chooser: the page changes, Play and Practice open that part.
- [ ] In a run: pause → the page → "Practice this": the run is left (and kept), practice opens on the section.
- [ ] Two players: Player 2 keeps their part.
- [ ] Chord boxes against what the highway shows, left-handed too.

## Package 4: from the song to the lesson

Every row with ">" leads somewhere:

- **Technique, scale, chord kind, progression → its lesson.** The table is the one lessons already use to find songs
  (`Links`), read the other way round, so there is one place that says "P8.2 is about pinch harmonics". It needs one
  addition: a lesson looks for a *good example* (12 palm mutes and up), the song page for *any* (one is enough), so a
  query names its subject apart from its threshold.
- Several lessons fit (bends have five): the first one not done yet. A tick shows the ones that are done.
- **A chord or scale without a lesson → the Reference page**, opened on that chord or scale.
- **"What this song asks of you"** at the top: the song's techniques and scales, the lessons done ticked, the missing
  ones first. The page then answers "can I play this, and what do I learn for it?"
- Leaving the lesson comes back to the song page, on the same section.
- From the pause menu the song is still open and a lesson needs the sound: the lesson rows ask "Leave the song and open
  the lesson?" first.

Done when: for the songs in `tools/prove-songs.txt`, every technique, scale and chord kind found has a lesson or a
Reference page, and the ones without are listed here.

**Done (2026-12-16).** A `LinkQuery` names its `Subjects`, `LessonsAbout` (Learn) reads them the other way round,
`SongLessons` (AppCore) says what a section or the whole song asks for. The index and the links from a lesson to the
songs are unchanged. Differences from the sketch:
- "What this song asks of you" is the list's first row, "The whole song", where the page opens; in a run it opens on
  the section the song is in, as before.
- Of several lessons, the one about little else comes first ("Suspended chords" before "Sixths, add9 and sus"), then
  the path's order; of those, the first not done.
- Power chords count as the degrees they stand for, so E5 C5 D5 leads to "Minor keys" (i VI VII).
- A chord's box opens the Reference on it. Chord kinds and progressions without a lesson have no row.
- A player of another kind of instrument than the part's gets no lessons from it: a keyboard part shows its scales
  without links (there are no keyboard lessons).
- **Without a lesson** (`SongOutlineTests.What_has_no_lesson_is_known` checks every technique, scale and chord kind the
  app can name, so more than the songs of `tools/prove-songs.txt`, which were not listed one by one): slap and pop
  have neither a lesson nor a page; locrian and the plain major chord have the Reference.
- Found on the way: opening a lesson cleared the focus of the page below (Learn's too), so Back landed on the first
  button; and a lesson set itself up before the song it was opened from had closed. A lesson now starts when its
  screen is entered.

Seen in stills, with keys pressed and without sound: the whole song and a section, a lesson and back, the Reference
from a chord, the question in a run and the lesson after it, the keyboard demo. Not heard, not clicked.

To check by hand:
- [ ] The whole song's list: are these the lessons you would expect? Finish one: the row offers the next lesson about it, or, when all are done, has a tick and stands at the end.
- [ ] A row → the lesson → Back: the same section, the same row.
- [ ] In a run: pause → the page → a row → "Open the lesson": the song is left, the lesson sounds (one left at a "Listen" or "Your turn" step too).
- [ ] A chord box → the Reference on that chord → Back. On a bass part too.
- [ ] Player 1 on a bass or a keyboard.

## Order

| # | Package | Why there |
|---|---|---|
| 1 | Play without seeking, summary, focus setting | The score is wrong today |
| 2 | Pause menu | Small, and needs "Practice here" from 1 |
| 3 | Song page | The larger piece, useful without 4 |
| 4 | Links to lessons and Reference | Builds on 3 |

Each is one pull request with stills, tests and its list to check by hand.

## Decided (the user, 2026-12-16)

1. **Seeking in play mode goes**, with "Practice from here" instead.
2. **The song page and the Songs screen's panel both stay**: the panel for choosing and starting, the page for looking
   into a song.
3. **Leaving a play run halfway** counts as a play when half the notes were judged, as now.
