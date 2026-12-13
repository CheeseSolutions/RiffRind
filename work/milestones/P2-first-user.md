# P2: the first outside user's feedback

Branch `p2-first-user`, 2026-11-22. The first person other than the user played RiffRind; this is what she
reported and what was done about it. The general look of the app is a separate pass: `work/milestones/P2-ui-pass.md`.

| She said | Cause | Now |
|---|---|---|
| No way to tell whether the chosen output is the right one | The sound step only had a small status line; the proof was hearing your own guitar | A chime (`TestSound`: left, right, middle) plays by itself when an output is chosen in the setup, and from "Play a test sound" there and in Settings. The output level shows beside it, the setup asks "Did you hear the chime?" and says what to check when not. The audio state is a row with a light. Buffer, audio system and the rest of the step fold away under "More sound settings" |
| The highway made her nauseous: it moves for every chord | The camera eased towards every hand position, and Rocksmith charts anchor per chord | `HighwayCamera`: frames what is played in the next 4 s and stays put; moves only when notes would come in outside the picture (critically damped, never overshoots), narrows again only after 3 s of not needing the width. The zoom pulls back less per fret |
| Fret markers are missing | Only a faint tint on the marker frets' lanes | Inlays on the floor in front of the strings (3, 5, 7, 9, 15, …; two on 12 and 24), the lanes stay |
| The things under the notes (screenshot) | A translucent plate on the floor under each gem; at the strings it read as a second note | A thin faint line while the gem flies, nothing at the strings |
| A song opened in Play went on where practice had stopped; one song always started at its end | **Not reproduced** (a player-level test with a used stream, and two scripted runs practice → leave → play, all start at 0) | A song that is opened is seeked to its top explicitly (`ShellContext.Update`); tests pin it for the player (`A_new_player_on_a_used_stream_starts_at_the_top`) and the session. If it happens again: how the song was left and opened is what is needed |
| Couldn't seek back at the end | The "Song finished" menu had no position slider | It has; seeking back brings Resume back |
| Seeking doesn't work in practice | A seek outside the stretch that repeats jumped to its start, and every change in the menu (the speed too) did as well | `SongSession.Seek` keeps seeks inside the stretch (lead-in to just before its end); only a new stretch moves the song. The position slider covers the stretch |
| Choosing what to practice is awful | Two From/To rows stepping through 20 section names | `Ui.SectionStrip`: the song as one bar, a block per section (best score as a coloured edge, the play position as a line). Left/Right move, Select on a section inside the stretch makes it the stretch, on one outside extends to it; "Whole song" resets. The line under the bar says what Select will do |

Also: the pause menu's rarely used rows (record, detection take, about the song, settings) are under "More".

## To check with the guitar

- The setup from an empty configuration (`riffrind --config <empty folder>`): choose the output, hear the chime.
- Practice: pick a stretch on the strip, seek with Left/Right and the slider, change the speed while in it.
- Let a song end, seek back from the "Song finished" menu.
- The camera on a chord-heavy rhythm part: it should hardly move. (Since reworked into a planned path that zooms,
  `work/milestones/M8-renderer.md`; its constants `MaxKept`, `MinSteady`, `NarrowSteady`, `Ready` are the knobs.)
- Leave practice, open the same song in Play: it must start at 0:00.

## Second round (user, 2026-11-25)

- **A whole-song practice run skipped the song's intro.** Rocksmith charts mark their first section just before the
  first note (Hurricane: 17 s in), and the stretch started 2 s before its first section. A stretch that begins with
  the first section now starts at the song's top (`Practice.Start`); the strip's first block reaches back to 0.
- **The neck at the strings is a neck** (`HighwayView.DrawNeck`): a fretboard in front of the strings with fret
  wires, inlays (two on 12 and 24) and the fret numbers on it, and every wire stands up behind the strings as a fret
  bar. Its depth follows the camera's zoom, so the numbers are no longer cut off in the narrow picture.

## Third round (user, 2026-11-25)

- **Waiting for the right note was far too lenient** (a pluck carried the notes after it): with "Wait for the
  right note" on, every note is judged as played on purpose (`ExpectedGroup.Deliberate`: its own attack, at least
  the normal rules, loud enough), and an attack anchors only one note (`NoteVerifier` hands each attack to one
  deliberate note). A hammer-on or pull-off whose attack isn't heard stops the song too; plucking it moves on.
- **The practice stretch is a two-handled range** over the sections (`Ui.SectionStrip`): Left/Right move one end,
  Select switches ends, a pointer drags the nearer end.
- **Song tones** (`SongTonesScreen`): a dropdown per tone (`Ui.Dropdown`, new), the part and sections that use it
  and its share of the notes, **Listen** (the song from where the tone is first used, up to 20 s, with the guitar
  through the chosen tone; from the pause menu the song goes back to where it was), and a **Done** button.
- **Cloning tones**: the Studio's "Duplicate" is now "Clone", next to Edit.

## Fourth round (user, 2026-11-25)

- **Waiting for the right note still took other notes of the scale.** Measured per interval (single notes, the
  chart asking for X while something else is played): the octave above X passed the wait rules 78 % of the time
  (GuitarSet) / 88 % (synthesized plucks), the fifth above 13 %, the octave below 12-21 %, a fourth or sixth up to
  18 %. Their partials are a subset of X's, which the salience and the neighbour margin don't tell apart. New
  feature `NoteFeatures.Super` (`HarmonicSpectrum.Unshared`): X's partials that a higher note lacks (the odd ones
  for the octave, those off every 3rd for the fifth, every 4th for the fourth) against those it shares. The wait
  rules (`DetectionPreset.Deliberate`, `Thresholds.Deliberately`) want `Super` >= -2 and `Sub` >= 0.5 (or struck over
  the octave below by 2): the octave above now passes under 1 %, the fifth 1 %, the octave below 4-10 %; true notes
  lose 0.4-1.5 points. The other presets are unchanged. The benchmark has a "Wait" row (`Checks.Rates`).
- Replayed (`tools/RiffRind.Takes --wait`) on a synthesized bad take of the test chart (each note answered with the
  next scale note, the octave up, the fifth up, then the right note): before, every note was released by the octave;
  now by the right note.
- **The song ran past notes that weren't played** (Hurricane's lead, practice wait, ~0:29: after the E4+B4 strums,
  the run 11-12-11-9 at 80 ms a note). A note still ringing passed for a new one at any small attack near it (fret
  noise, a brushed string): the anchored onset satisfied the timing rule, and with nothing else rising `Fresh` said
  nothing. Reproduced: F#4 ringing, a faint click 0.6 s later, accepted. New feature `NoteFeatures.Rise` (dB the
  note's own partials rose at the attack; a ringing note measured about -2) and `Thresholds.PartialRise` in the wait
  rules: 3 dB for single notes, -1 for dyads and chords (their strings rise less when strummed again). Wait rows:
  single ringing notes rejected 77.8 -> 86.9 % (synthesized), not struck 97 -> 99 %; played notes -0.3 (single),
  -1 (dyads), -0.3 (chords). `tools/RiffRind.Takes --chart <song> [track] --from s --to s` lists a passage's notes;
  `--wait` now judges the flowing notes as deliberate, like the game.
- **After Restart in the pause menu the song never stopped again** (user, wait on). If the song was waiting at a
  note when the menu opened, the wait stayed set after the song was started again, and `PlayDetection.Update`
  returned early while waiting: nothing was queued or judged for the rest of the run. Starting the song (Resume,
  Restart, a seek) now ends the wait; the notes from there, the waited-for one included, are judged again.
- **Practising a section dropped the player into the part before it** (Hurricane's "Riff" at 75 %, wait on). The
  stretch starts 2 s early (`SongSession.LoopLeadIn`) and the Riff starts mid-run, so the lead-in held the E4+B4
  strums; they were judged, and a miss stopped the song there, before the stretch. Practice now judges only the
  stretch (`PlayDetection`: groups and holds in [`Loop.Start`, `Loop.End`)); the lead-in is for getting ready, and
  nothing after the end is judged either. `--chart` also lists the sections.
  That let the run's first notes (11-12-11-9, before the marker) pass unplayed (user): a stretch that starts inside a
  quick run is judged from the run's start (`PlayDetection.JudgedFrom`: notes at most 0.15 s apart, begun at most
  1 s before; a longer passage the stretch cuts is judged from the section's start).
- **Waiting for the note, rebuilt** (user: "I pluck something random and we advance a few notes"). The old design
  let the song play on and stopped it only once a miss was known (0.2-0.35 s later: three or four notes of a quick
  run), stepped back, then judged 0.2 s windows against the clock; every stop, seek and restart put the expected
  times out of step with what was shown. Now the game follows the notes: every attack heard is judged against the
  next note to play, in turn, whenever it comes (`NoteVerifier.Follow`, `LiveDetector.Follow`, `FollowNote`;
  `Verdict.Attack` says which attack), with the deliberate rules; a right one makes the following note the one to
  play, a wrong one changes nothing but the score. The song plays on up to the note to play and stops there
  (`PlayDetection.Wait`, 0.15 s of grace for the verdict of a note played on time); notes may be played ahead. An
  attack within 40 ms of an accepted one plays nothing (one pluck heard twice). `NoteVerifier.Enough` holds the
  "group played" rule. `tools/RiffRind.Takes --wait <wav> <song> [track] --from s --speed x` replays a plain
  recording this way. Synthesized bad take of the test chart: 32 notes played by the right pluck, 96 wrong plucks
  rejected. The user's Hurricane recordings: each E4 pluck plays one note; extra attacks between plucks are rejected.
  Seen there: some real E4+B4 strums count one string of two, so the song waits a moment (strict, not lenient).
- **The high e's fret-22 bends could not be got past** (Hurricane's Riff: D6 bent a whole tone, there 0.12 s after
  the pick, and a pre-bend sounding E6). The attack window (15-60 ms after the pick) catches a fast bend on its way
  up, where neither pitch matches: synthesized, a bend reaching the tone in 60 ms was refused. A bent note is now
  tried along its bend, every half semitone (`ExpectedGroup.BendLow`/`BendHigh`, `FollowNote`, from
  `DetectionPlan.BendRange`: up to the bend's top, down to the fretted pitch for a pre-bend). Bends reaching the tone
  in 0, 30, 60 and 120 ms are followed; a note two or five frets low or an octave below is not.
  `--chart` shows bend points.
- **Waiting for the notes shows the note to play, not misses** (user: the ghost notes and "miss" labels confused).
  `NoteResults.Next`/`Waiting` name the group to play; a wrong attack is `NoteResults.Wrong` (a miss in the score,
  timed on `WallNow` since the song's time stands still) and shows no "MISS". The highway keeps the note to play at
  the line, bigger, pulsing while the song waits, with a ring of light, its fret lit and its fret number and
  techniques above it; a wrong attack makes it flare amber (`HighwayView.ExpectedNote`). Notes the song passes
  without judging them leave at once instead of lingering 0.35 s. The tab boxes the note to play (amber on a wrong
  attack). Not yet seen by the user.
- The user finds the pause menu's "More" page "absolutely horrid": to be redone with the UI pass.
- Test chart for the guitar: `~/Music/RiffRind/Songs/RiffRind Wait Test` (G major, two octaves, a note every two
  beats at 80 bpm, a click track as its audio; generated, not in the repository).

