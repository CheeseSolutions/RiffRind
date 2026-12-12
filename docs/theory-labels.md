# Theory labels: chord names, keys and degrees

Asked for by the user (2026-11-26) so that beginners learn what they are playing: the chord names, the key, and
each chord's degree in it (I–IV–V, vi, ♭VII), the scale of each riff or solo run, and a summary per section in
the song details. Branch `theory-labels`.

## What the player sees

- **Tab:** each chord's name over the staff with its degree after it, smaller, in the section colour ("Em vi").
  A section label carries the key where it is set or changes ("Verse · G major").
- **Highway:** the degree beside the chord name over the chord frame; the section heading at the top always
  carries the key ("1st Verse · G major").
- **Scales:** the tab names each single-note passage's scale in light blue over it, with a thin line along the
  passage (a passage in the same scale right after another gets the line only). The highway shows the passage
  being played, or coming within 2 s, under the section heading: "E minor pentatonic  A5 down to G3 · frets 12–15".
- **Scale positions** (branch `scale-positions`, asked for by the user 2026-11-26): while a passage plays (from a second
  before it), the highway shows its scale on the strings at the now line: a white dashed outline of a note on every
  fret of the scale (gold on the root), so a note of the scale lands inside one (the user's idea; round dots got mixed
  up with the inlays), over the frets the passage uses (at least a 4-fret box; open strings behind the nut
  when it plays them). A passage that moves further than a hand spans (more than 5 frets) shows only the frets around
  the hand position half a second ahead. Profiles → "Scale positions on the highway" (on by default,
  `ViewSettings.ScalePositions`; greyed out when Music theory is off). Data: `ScalePhrase.Positions`/`Wanders`.
- **Arpeggios** (asked for by the user 2026-11-29): while a chord is picked string by string, the highway shows that
  chord's notes instead of the scale's, the same dashed outlines (root gold, degrees in the chord with Scale degrees on),
  from a quarter of a second before its first note, and its name under the section heading ("Am arpeggio"). Data:
  `ChartTheory.Arpeggios`/`ArpeggioPositions`/`ArpeggioNames`, from `Game.Arpeggios.Find` (the chart's arpeggio
  handshapes, or runs found in the notes, see docs/ghost-hands.md, last section). Same switch as the scale positions.
- **Song details** (song list → Details, pause → About this song): the key and where sections leave it, and per
  part and section its chord progression ("E5 G5 A5 C5 D5 (i5 III5 iv5 VI5 VII5) ×4"; "×4+" when the last round
  stops early; longer than 12 chords is cut with "…") and the scales played. A section listed already with the
  same name and content isn't repeated.
- **Profiles → Music theory:** Off / Chord names and keys / Names, keys and degrees (default, `ViewSettings.Theory`).
  Off hides the chord names too (they used to be always on).

## How it is worked out

All of it is computed once per part in `ChartTheory` (`ChartData.Theory`; the details screen builds it alone):
`ChordNames`, `ChordNumerals`, `SectionKeys`, `SectionTitles`, `KeyChanges`, `Phrases`, `Progressions`.
Nothing allocates per frame.

- **Chord names** (`ChordNamer.FromPitches`, `RiffRind.Music/ChordNamer.cs`): the shape's frets and the track's tuning give
  the exact sounding notes, so nothing is guessed. Every sounding note must belong to the chord and every chord
  note must sound (the fifth may be left out of a chord of four or more). A chord on its lowest note wins over a
  slash chord (C6, not Am7/C), then the plainer kind. The chart's own name is kept when it parses and fits the
  frets; one that doesn't fit (a shape named for another tuning, "E5" over D♯ pitches) or doesn't parse is
  replaced. Muted strums get no computed name. Names are spelt in the key (B♭ in F major, A♯ in B major).
- **Chord kinds** (`ChordQuality.All`): the tuner's ten plus 6, m6, add9, madd9, 9, 7sus4, m7♭5, dim7. The tuner's
  `ChordGuesser` keeps the first ten (`ChordQuality.Common`): from sound, a rarer kind is more often an overtone.
- **Key** (`SongKeys`, `RiffRind.Game`): the pitch classes of all main parts together, each note weighted by how long it is
  heard (sustain or up to the next attack, 0.05–1.5 s), matched against the Krumhansl–Kessler profiles
  (`KeyFinder`). Relative major and minor are close; when they fit within 0.12, the song's last (else first)
  lowest note decides. Every seat sees the same key.
- **Key changes per section:** a section keeps the song's key unless (a) its own best key fits 0.15 better, (b) it
  has ≥ 6 s of weighted notes, (c) ≥ 5 % of what it plays lies outside the song's scale and the new key explains
  at least two thirds of that, and (d) the new key is not the relative one. (c) exists because riffs centre on
  another note of the same scale: Hurricane's riff (D5 E5 G5 A5 C5) fits D major best, but it is all E minor.
- **Numerals** (`MusicalKey.Numeral`): upper case with a major third, lower case with a minor one; without a third
  (power chords, sus) the case of the key's own chord on that degree (E5 in E minor is i5, A5 is iv5). Off the
  scale: ♭ or ♯ (♭VII, ♭VI, ♯iv°); in minor, vii° of harmonic minor keeps no sign. Then the kind: V7, Imaj7, vii°,
  iiø7, III+, I5, Vsus4. A slash chord's bass is left out.

- **Passages** (`ChartTheory.FindPhrases`): runs of single notes and double stops outside chords, cut at a rest of
  more than 1 s (from the end of one note to the next attack), at a chord and at a section start; at least 6
  pitched notes. Its range is first note to last ("A4 down to E3"; same note: lowest to highest), and the frets
  when the hand stays within 5 (open strings don't count).
- **Scales** (`ScaleFinder`): the notes weighted as for the key; the cheapest of minor/major pentatonic, blues,
  major blues, natural minor, major, dorian, mixolydian, harmonic minor, phrygian, lydian, on any played root.
  Cost: the number of notes, + 40 × the share outside the scale (at most 10 % allowed: passing notes), + 3 off
  the key's tonic, + 0.5 for a minor scale in a major key or the other way. At least 4 distinct notes.

`tools/RiffRind.Takes --theory <song file> [--progressions]` lists the song's key, each section's, and every part's chord changes
as the views show them, its scales (~) and with `--progressions` the details screen's progressions.

## Checked

Unit tests (`RiffRind.Music.Tests/TheoryTests`, `RiffRind.Game.Tests/SongKeysTests`). On the user's songs:

- *Rock You Like a Hurricane* (Rocksmith): E minor throughout; i5 III5 iv5 VI5 VII5.
  Solos: E minor pentatonic, E blues (frets 12–17), E dorian; bass lines E natural minor.
- *Wanted Dead or Alive* (Guitar Pro): G major, D V, Cadd9 IVadd9, G I, F ♭VII; the intro and first interlude
  come out as D minor (they play F naturals around D). Arguable; the key override below would settle it. The
  12-string's fills are D major pentatonic and G mixolydian, the lead's solo G minor pentatonic.

## Open

- The player can't correct a key yet (planned: kept in `<chart>.riffrind.json`, set from the song details).
- Scale positions: checked by the user (2026-11-26).
- Checked by the user in the game (2026-11-26): "look ok".
