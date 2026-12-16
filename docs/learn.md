# Learn: lessons for theory and technique

Asked for by the user (2026-11-28). A **Learn** item under Play in the main menu: organised lessons that take a
player from knowing nothing to naming chords, recognising scales and progressions, and thinking in relations
(degrees, transposition), alongside the techniques of both hands. Each lesson has hands-on practice and, where it
applies, "Check out X in song Y" links into the player's own library. Supersedes M11's "exercises" (PLAN §8); the riff
repeater and speed-up already exist in practice mode.

**Status: plan reviewed by the user (2026-11-28), curriculum accepted as a first pass; decisions in §9.** L1–L6 merged (L5 and L6 without the user's check, at their request); every lesson is written (§15).

## 1. What the player sees

Main menu: **Play · Learn · Studio · Tuner · Profiles · Gear · Settings · Quit**.

**Learn screen** (one screen, like Songs):
- Left: the courses (**Theory**, **Technique**, **Ear**) and **Reference**. Under each course its units. All
  lessons are open (§9 D2): newcomers follow the path, players with gaps pick what they miss.
- Middle: the lessons of the focused unit, with a state each: new, started, done, and the best score in percent
  (no stars or grades until M10's scoring design, §9 D10). At the top, **Continue**: the next lesson of the
  suggested path (§3).
- Right: the focused lesson's card: what it teaches in one line, its parts, how long (≈ minutes), what it builds on,
  the best score, and a preview of its song links.

**Lesson screen**: a lesson is a short row of **steps**, done in order, each can be repeated; Left/Right (or the
guitar's buttons) go back and on. Step kinds:

| Step | What happens | Built on |
|---|---|---|
| **Read** | One idea per page: 2–4 short paragraphs and a figure. Every figure can sound (Confirm plays it) | `Gui.Fretboard`, `Gui.ChordDiagram`, new figures (§5) |
| **Watch** | A generated chart plays on the highway (or tab) with ghost hands and the synthesized guitar through the seat's tone, slowly first | `PlayScreen`, `PartSynth`/`PartAudition`, ghost hands |
| **Try** | The same chart for the player: wait mode first, then in time, speeding up after a good round (practice's rules). Passes at 80 % | `PlayDetection`, `Practice` |
| **Quiz** | 5–10 generated questions, answered **by playing** (a note, an interval, a chord) or by choosing (a name, a numeral). New ones each time | detection, `ChordListener`, `Gui` |
| **Listen** (technique) | The technique as it should sound and as it often goes wrong, side by side; then the player's own take played back next to it | `PartSynth` extended, `TakeRecording` (§6) |
| **Check out** | 3 places in the player's songs that use what was learned; More lists the rest. Opens practice on that section | `LearnIndex` (§7) |

Lessons are written for **any instrument**: string count, tuning, handedness and bass come from the seat's gear and
profile, so every fret position, shape and exercise is worked out, not written down (as `ChordFingerings` already
does). A lesson that only makes sense on a guitar says so on a bass.

**Forced view settings** (§9 D9). Inside a lesson, and in a song opened from a lesson's Check out, the lesson decides what
the highway shows, whatever the profile says: e.g. the scale lesson shows scale positions (its own scale, not the
one the passage was named by), with **degree labels** (1 ♭3 4 5 ♭7) on the outlines instead of plain rings; the
progression lesson shows numerals. The profile's settings come back when the lesson or song is left; only what the lesson is about is forced. A small chip on
the play bar says "Lesson view" so it isn't a surprise.

**Reference** (always open, no exercises): chord dictionary (any root and kind, all fingerings in the gear's tuning),
scale explorer (any root and scale, whole neck, degrees, CAGED/box overlay), interval map, circle of fifths, a key's
chords. Mostly existing theory code with new figures; doubles as each lesson's "look it up again".

## 2. Answering with the guitar: what detection can honestly judge

The lessons lean on what detection does well and avoid what it can't (M9, `docs/detection-accuracy.md`):

| Can judge | Can't (yet) |
|---|---|
| A single pitch, anywhere on the neck (tuner quality) | **Which string** a note was played on (string ID 87.7 %): "play it on the A string" is shown, not checked |
| A chord's notes as a whole (`PlayDetection.Enough`, `ChordListener`) | Dyads are weak (77.6 %): two-note exercises use wait mode only |
| Timing of attacks (onsets, ±10 ms class) | Quick passages (86.5 % single): fast exercises use the speed-up, not raw tempo |
| Bend arrival, slides, sustains (holds) | **Palm mute vs open, pinch harmonic vs plain note, vibrato quality**: only the attack is checked today (§6 adds checks) |

Quiz answers by pitch class ("play any C") and by pitch ("play the C at the 8th fret") work today. The exercises for
string-specific ideas (octave shapes, the B-string shift) check pitch and *show* the intended position.

## 3. The suggested path

Lessons are never locked (§9 D2); the path only decides **Continue** and the order in the list. It
interleaves the two courses so theory is used on the guitar as soon as it is learned:

| Stage | Goal | Lessons (ids from §4) |
|---|---|---|
| 1 First week | Hold it, tune it, read tab, play open strings and first notes in time | P1.1–P1.6, T1.1–T1.3, T2.1–T2.2 |
| 2 First chords | Strum Em, Am, E, A, D, G, C; change between them; know what a chord is | P3.1–P3.5, T4.1–T4.3, T2.3–T2.5, P2.1–P2.3 |
| 3 Rhythm guitar | Power chords, palm mutes, barre chords; notes on the low strings; keys and I–IV–V | P3.6–P3.9, P7.1–P7.3, T1.4–T1.6, T3.1–T3.4, T5.1–T5.3, T6.1–T6.3 |
| 4 First lead | Minor pentatonic, bends, slides, hammer-ons, vibrato; relative minor; blues | T5.4–T5.7, P4, P5, P6.1–P6.4, T6.4–T6.5 |
| 5 Fluent | All pentatonic boxes, the major scale on the whole neck, borrowed chords, transposition, capo, tunings, seventh chords | T5.8–T5.10, T6.6–T6.8, T7, T8.1–T8.3, P6.5–P6.7, P8, P9 |
| — Ear, alongside | Intervals and chord kinds by ear from stage 2, progressions and the home note from stage 4, transcribing in stage 6 | E1 with stage 2, E2 with stage 3, E3 with stage 4–5, E4 with stage 6 |
| 6 Advanced | Extensions and voicings, modes, harmonic minor, arpeggios, playing over changes, tapping, sweeps, fingerstyle | T8.4–T8.6, T9, T10, P10, P11 |

"A really good standard for everyday guitar" is the end of stage 5: name any chord from its shape, say the key and
the numerals of a progression, see which scale a riff or solo uses and where it lies on the neck, move all of it to
another key.

## 4. The curriculum

Ids: **T** = theory, **P** = playing technique. ~"Try" is the hands-on part; "Links" is what Check out looks for (§7;
"—" = no song link makes sense). Every theory unit ends with a **review quiz** mixing its lessons (not listed).

### Theory

**T1 The fretboard and notes**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T1.1 | Strings, frets and tab | String numbers and names, frets, how tab shows them, how the highway shows them | Play the fret the tab says; then read a 4-bar tab line | — |
| T1.2 | The musical alphabet | A–G, half and whole steps, ♯ and ♭, the two natural half steps (E–F, B–C), enharmonics | Climb one string fret by fret saying the names; quiz: "play the note a half step above" | — |
| T1.3 | Notes on the low E and A strings | The two root strings, landmarks at 3/5/7/9/12 | Quiz: play the named note on the low strings (timed, gets faster) | — |
| T1.4 | Octaves | The octave shapes (2 strings + 2 frets, 3 strings, the B-string shift), the 12th fret | Play a note, then all its octaves | Riffs in octaves |
| T1.5 | Every note on the neck | Finding any note from a root string by octave shapes | Quiz: "play every C you can find in 20 s" | — |
| T1.6 | Why tuning works | Unisons at the 5th fret (4th on the G string), tuning by ear, A = 440 | Tune one string to the next by ear, the tuner checks | — |

**T2 Rhythm and time** (judged on attack timing; the click is `ClickOverlay`)

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T2.1 | Beat, tempo, bars | Pulse, bpm, counting 1-2-3-4, bar lines | Muted strums on every beat at 70 bpm, then 100 | — |
| T2.2 | Note values | Whole, half, quarter, eighth notes and rests; how tab and highway show length | Patterns of quarters and eighths on one string | — |
| T2.3 | Strumming patterns | Down on the beat, up on the "and", the pendulum hand, missing on purpose | Four common patterns on Em | Songs strummed in 8ths |
| T2.4 | Sixteenths, dots and ties | 1-e-and-a, dotted notes, ties across beats | 16th-note muted strums, a dotted rhythm | Gallops (P9.2) |
| T2.5 | Syncopation | Accents off the beat, pushes into the next bar | Strum a pushed pattern | Syncopated riffs |
| T2.6 | Triplets and swing | Three in a beat, the shuffle feel, swung eighths | A shuffle on E5–E6 | Shuffles, swung parts |
| T2.7 | Time signatures | 4/4, 3/4, 6/8, 12/8, odd meters (5/4, 7/8) | Count and strum a waltz and a 6/8 | Songs in 3/4, 6/8, odd meters |

**T3 Intervals**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T3.1 | What an interval is | Distance in half steps, naming by number, why "3rd" | Play two notes N frets apart, name them | — |
| T3.2 | Seconds and thirds | m2, M2, m3, M3; on one string and across strings | Quiz: play the M3 above the shown note | — |
| T3.3 | Fourths, fifths and the octave | P4, P5, P8; why the power chord is root + 5th | Play root–5th–octave shapes | Power-chord riffs |
| T3.4 | Sixths, sevenths and the tritone | m6, M6, m7, M7, the tritone (♯4/♭5) | Quiz across the neck | Tritone riffs (metal) |
| T3.5 | Interval shapes on the neck | Each interval's shape on adjacent strings; the B-string shift | Quiz with the shape hidden after a while | — |
| T3.6 | Inversions and compound intervals | 3rd ↔ 6th, 9 = 2, 11 = 4, 13 = 6 | Quiz: the 9th above a note | — |

**T4 Chord basics**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T4.1 | Triads | Root, 3rd, 5th; stacked thirds | Build C, then G, from single notes; then strum them | — |
| T4.2 | Major and minor | One note apart (the 3rd); the sound of each | Switch E ↔ Em, A ↔ Am, D ↔ Dm; quiz: is it major or minor (heard) | Songs built on one major and one minor chord |
| T4.3 | Reading chord names | C, Cm, C5, C7, Cmaj7, Cm7, Csus4, C/G, what each part says | Quiz: chord box → name, name → play it | — |
| T4.4 | Power chords | Root + 5th (+ octave), neither major nor minor, why distortion likes them | Movable E5–A5 shapes, named by their root (T1.3) | Power-chord sections |
| T4.5 | Suspended chords | sus2, sus4, how they resolve | Dsus4–D–Dsus2–D | sus chords |
| T4.6 | Diminished and augmented | dim, aug, their tension | Play and hear both | dim/aug chords |
| T4.7 | Inversions and slash chords | The bass note, C/E, G/B, walking bass lines in chords | A descending bass line under C | Slash chords |
| T4.8 | Barre chords as moving shapes | E-shape and A-shape barres, naming by the root under the index | Quiz: play F, B♭m, C♯ as barres | Barre chord sections |

**T5 Scales and keys**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T5.1 | What a scale is | A set of notes with a home; the major scale's W W H W W W H, on one string | Play C major along one string | — |
| T5.2 | The major scale in one position | Degrees 1–7, one box shape, the root's places | The scale up and down, wait mode, then in time | Major-scale passages |
| T5.3 | Keys | A key is a scale + a home; its sharps or flats; the key of a song as the app shows it | Quiz: is this note in G major? | Songs in the player's most played key |
| T5.4 | Minor pentatonic, box 1 | The guitarist's workhorse; its degrees (1 ♭3 4 5 ♭7) | Box 1 in E and A; a call-and-response lick | Minor pentatonic passages |
| T5.5 | Natural minor and the relative key | Same notes as the major a minor 3rd up, another home | G major ↔ E minor over a drone | Natural minor passages |
| T5.6 | Major pentatonic | The same box as the relative minor's, the other home | Box 1 rooted on the major; country-ish lick | Major pentatonic passages |
| T5.7 | The blues scale | The ♭5 blue note; major blues (♭3 → 3) | A blues lick bending into the blue note | Blues scale passages |
| T5.8 | All five pentatonic boxes | Connecting boxes up the neck, sliding between them | Each box in turn over a backing loop | Solos that move between boxes (`ScalePhrase.Wanders`) |
| T5.9 | The major scale everywhere | The CAGED shapes and how they join (3-notes-per-string in T10.1) | Each shape, then a run joining two | Major-scale passages |
| T5.10 | Finding the key | By the chords, the last chord, the bass, the melody; how the app does it | Hear a progression, choose its key | Songs that change key (`SongKeys` section keys) |

**T6 Harmony: chords in a key**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T6.1 | The chords of a key | Harmonising the major scale: I ii iii IV V vi vii° | Play the seven chords of G | — |
| T6.2 | Roman numerals | Numbers instead of names; case for major/minor; reading the app's labels | Quiz: chord → numeral in a given key, both ways | Any song, numerals shown |
| T6.3 | I–IV–V | The three-chord song | I–IV–V in G, A, E | Sections that are I–IV–V |
| T6.4 | The 12-bar blues | I7 IV7 V7, quick change, turnaround | A 12-bar in A with shuffle (T2.6) | 12-bar blues forms |
| T6.5 | Minor keys | i iv v, i ♭VI ♭VII (the rock minor), the major V from harmonic minor | i–♭VI–♭VII–i in E minor | i–♭VI–♭VII and friends |
| T6.6 | The pop progressions | I–V–vi–IV, vi–IV–I–V, I–vi–IV–V, ii–V–I | Each one in two keys | Each progression by its numerals |
| T6.7 | Borrowed chords | ♭VII, ♭VI, iv in a major key; why rock is full of them | Add ♭VII to I–IV | ♭VII and iv in major keys |
| T6.8 | Cadences | Authentic V–I, plagal IV–I, deceptive V–vi, half cadence | Hear and choose the cadence | Sections ending on each |
| T6.9 | Hearing progressions | Common progressions by ear (with the numerals hidden) | The app plays, the player names the numerals | Songs with the player's taste (§7) |

**T7 Thinking in relations: transposition**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T7.1 | Same shape, other root | Movable shapes keep their relations; a riff is a pattern of intervals | Play a riff, then from another root | — |
| T7.2 | Numbers, not names | A progression as numerals is key-free; the Nashville number system | Play "I–vi–IV–V" in the key the app picks | A progression found in songs in different keys |
| T7.3 | Transposing | Moving melodies and chords to another key, by numbers and by shape | Transpose a 4-bar tune up a 4th | — |
| T7.4 | The capo | What it does, capo maths (shapes vs sounding key) | Play G shapes with a capo at 2: name what sounds | Songs played with a capo |
| T7.5 | Other tunings | Half step down, drop D, D standard, open G/D: what moves, what doesn't | Power chords with one finger in drop D | Songs in each tuning the gear can do |
| T7.6 | Modulation | Key changes: up a step, to the relative, to the parallel | Hear and spot the change | Songs that change key |

**T8 Seventh chords and beyond**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T8.1 | Three sevenths | 7, maj7, m7: sound and job (V7 pulls home) | Shapes on the 6th and 5th string | Seventh chords |
| T8.2 | Half-diminished and diminished 7 | m7♭5 (ø7), dim7, the leading-tone chords | Shapes, then in a minor ii–V–i | ø7, °7 |
| T8.3 | A key in sevenths | Imaj7 ii7 iii7 IVmaj7 V7 vi7 viiø7 | The seven chords in C | Jazzy progressions (ii7–V7–Imaj7) |
| T8.4 | Sixths, add9 and sus | 6, m6, add9, madd9, 7sus4: colours on top of a triad | Cadd9, Gsus4-type rock shapes | Each kind |
| T8.5 | Ninths and further | 9, 11, 13; which notes to leave out | Dominant 9 funk shapes | 9 chords |
| T8.6 | Voicings | Shell voicings (1-3-7), triads on string sets, drop-2 | One progression in three places on the neck | — |
| T8.7 | Altered chords | 7♯9 (the "Hendrix chord"), 7♭9, the tension they add | 7♯9 shape | Needs 7♯9 in `ChordQuality.All` |

**T9 Modes and more scales**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T9.1 | What a mode is | The major scale from another degree; relative vs parallel view | Play D dorian = C major from D, over a D drone | — |
| T9.2 | Dorian | Minor with a natural 6 | A dorian lick over Dm–G | Dorian passages |
| T9.3 | Mixolydian | Major with a ♭7; rock and blues | A mixolydian riff over A–G–D | Mixolydian passages |
| T9.4 | Lydian and Phrygian | ♯4 dreamy, ♭2 dark | Licks over a drone | Lydian, phrygian passages |
| T9.5 | Locrian | Why it is rare | Hear it | — |
| T9.6 | Harmonic minor | The raised 7th, the major V in minor, phrygian dominant | A neo-classical lick | Harmonic minor passages |
| T9.7 | Melodic minor | Only the idea and its jazz use | Hear and play once | Needs the scale in `Scale.All` |

**T10 Playing over chords**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| T10.1 | Three notes per string | The 3NPS system for speed and range | Two 3NPS shapes joined | Fast scale runs |
| T10.2 | Arpeggios | Triads and sevenths across the neck | Arpeggiate a progression | Arpeggiated sections (`Technique.Arpeggio`, handshapes) |
| T10.3 | Chord tones | Landing on the 3rd of each chord; targeting | Improvise a target note per chord (judged: the note on the downbeat) | — |
| T10.4 | One scale or the changes | When a pentatonic covers the song, when to follow the chords | Solo over a backing loop with both | Solos whose scale changes per chord |
| T10.5 | Reading a whole song | Form (verse/chorus/bridge), key, progressions, scales: the song page explained | Analyse a song from the library with the app's labels hidden, then compare | Any song |

### Playing technique

**P1 First steps**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P1.1 | Holding the guitar and pick | Posture, sitting/standing, pick grip, thumb behind the neck | — (a short video-like ghost-hand demo) | — |
| P1.2 | Tuning up | The Tuner screen, the strings' names, a quick re-tune | Tune the guitar with the tuner | — |
| P1.3 | Open strings | Picking one string cleanly, down-strokes | Open strings in time | — |
| P1.4 | Fretting a note | Finger just behind the fret, pressure, finger numbers | Notes on one string, fingers 1–4 | — |
| P1.5 | Alternate picking | Down-up, the wrist, steady eighths | Eighths on one string, then across two | Alternate-picked riffs |
| P1.6 | Your first riff | Putting P1.3–P1.5 together | A one-string riff, then two strings | Easy single-string riffs |

**P2 Fretting hand and picking hand**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P2.1 | One finger per fret | The 1-2-3-4 chromatic, hand in position | Chromatic across all strings, speeding up | — |
| P2.2 | String crossing | Inside/outside picking | Crossing drills | — |
| P2.3 | Down-picking | All downs for drive (metal, punk) | Down-picked eighths at rising tempo | Down-picked riffs (`Note.Stroke`) |
| P2.4 | Position shifts | Moving the hand along the neck without a gap | Shifting runs | Passages that shift |
| P2.5 | Economy and hybrid picking | Downs across strings, pick + finger | Drills | — |
| P2.6 | String skipping | Skipping strings accurately | Drills | — |

**P3 Chords**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P3.1 | First chords: Em and Am | Fingering, letting every string ring, checking string by string | Each chord, then strummed | Songs with Em/Am |
| P3.2 | E, A, D | | Each, then changes | |
| P3.3 | G and C | | Each, then G–C–D | Songs on G–C–D |
| P3.4 | Changing chords | Pivot fingers, the one-minute change drill | One-minute changes, counted | — |
| P3.5 | Strumming with chords | P3 chords with T2.3's patterns | A strummed progression | Strummed songs |
| P3.6 | Power chords | Two- and three-finger shapes, muting the rest | A power-chord riff | Power-chord riffs |
| P3.7 | Muting unused strings | Fret-hand and thumb muting for clean chords | A loud strummed power chord without noise | — |
| P3.8 | Barre chords | F and Bm, pressure, building them up | Barres, then changes | Barre sections |
| P3.9 | Arpeggiating chords | Picking a chord string by string, let ring | Picked open chords | Arpeggiated sections |

**P4 Legato**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P4.1 | Hammer-ons | Sounding a note with the fretting hand only | Pairs, then three-note runs | Hammer-on heavy passages |
| P4.2 | Pull-offs | Flicking off, including to an open string | Pairs, then runs | Pull-off passages |
| P4.3 | Trills and legato runs | Combining them, evenness | Trills, a legato pentatonic run | Legato runs |

**P5 Slides**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P5.1 | Slides between notes | Keeping pressure, arriving in time | Slides of 2, then 5 frets | Slides |
| P5.2 | Slides in and out | From and to nowhere (unpitched slides) | Slide-in licks | Unpitched slides |

**P6 Bends and vibrato** (judged: the bend arrives in pitch; P6 gets a live pitch meter, §6)

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P6.1 | Half-step bends | Pushing with three fingers, hearing the target | Bend to the shown pitch | Half-step bends |
| P6.2 | Whole-step bends | The standard bend, in tune | Fret the target, then bend to it | Whole-step bends |
| P6.3 | Bend and release | Coming back down in pitch | Bend–release licks | Releases |
| P6.4 | Vibrato | Finger and wrist vibrato, width and speed | Hold a note with even vibrato (measured, §6) | Vibrato notes |
| P6.5 | Pre-bends | Bending before picking | Pre-bend and release | Pre-bends |
| P6.6 | Unison and double-stop bends | Bending to a fretted note's pitch | Unison bends | Double-stop bends |
| P6.7 | Bends with vibrato | Holding the bend while adding vibrato | Bend + vibrato | Bent vibrato |

**P7 Muting**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P7.1 | Palm mutes | The heel at the bridge, how far in (§6 compares) | Chugged E5s | Palm-muted sections |
| P7.2 | Dead notes | Fret-hand mutes, percussive strums | Scratch strums between chords | Dead-note heavy parts |
| P7.3 | Chugs and accents | Mixing muted and open hits | A palm-muted riff with open accents | Metal riffs (palm mute + accents) |

**P8 Harmonics**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P8.1 | Natural harmonics | 12th, 7th, 5th fret; touching, not pressing | Harmonic chimes | Natural harmonics |
| P8.2 | Pinch harmonics | The thumb's edge after the pick, where along the string, gain helps | Pinch harmonics on a fretted note (§6 compares) | Pinch harmonics |
| P8.3 | Tapped harmonics | 12 frets above the fretted note | Tapped harmonics | — (no chart flag) |

**P9 Speed and feel**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P9.1 | Tremolo picking | Fast, even picking from the wrist | Tremolo on one note, then a melody (evenness measured) | Tremolo picking |
| P9.2 | Gallops | ♪♬ and ♬♪ rhythms | Gallops on E5 | Gallop riffs (rhythm pattern) |
| P9.3 | Accents, staccato, let ring | Dynamics and length | A riff with accents and stops | Accents, staccato |
| P9.4 | Building speed | Metronome, bursts, the speed-up, relaxing | A run from 60 % to 100 % | Fast passages near the player's level |

**P10 Advanced techniques**

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P10.1 | Tapping | The picking hand's finger on the neck, with pull-offs | A tapped triplet arpeggio | Taps |
| P10.2 | Fret-hand tapping | Hammer-ons from nowhere | Drills | `FretHandTap` |
| P10.3 | Sweep picking | One stroke across strings, muting each | Three-string sweeps | Sweeps (arpeggio + one-direction strokes) |
| P10.4 | Whammy and dives | If the guitar has a bar (a Watch step: the ghost hand reaches for it and holds it) | — | Uses of the bar (Guitar Pro tabs; `Count.Bar`) |

**P11 Fingerstyle** (since Fingering 2 the ghost hand plays with its fingers and marks p, i, m, a: `docs/fingering.md` §9)

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| P11.1 | Thumb and fingers | p-i-m-a, which finger takes which string | Arpeggio patterns | — |
| P11.2 | Travis picking | Alternating thumb bass, melody on top | A Travis pattern on C and G | — |
| P11.3 | Pinch and pluck | Thumb + finger together, plucked chords | Patterns | — |

### Ear

The sounds come from `PartSynth` through the seat's tone. Answers are chosen or played back; theory lessons reuse
these as quiz kinds from L2 (T4.2's "major or minor", T6.8, T6.9), the course gathers and extends them.

| Id | Lesson | Teaches | Try | Links |
|---|---|---|---|---|
| E1.1 | Higher or lower | Pitch direction, same or different | Two notes: which is higher | — |
| E1.2 | Play it back | Matching a heard note on the guitar | The app plays a note, the player finds it (judged by pitch) | — |
| E1.3 | Intervals by ear: 3rds, 4ths, 5ths, octaves | Hearing each one's character | Name the interval; then play it back from the given root | — |
| E1.4 | Intervals by ear: all of them | Seconds, sixths, sevenths, the tritone | Name and play back | — |
| E2.1 | Major or minor | The two triads' colours | Name the chord kind | — |
| E2.2 | Chord kinds | 5, sus, 7, maj7, m7, dim, aug | Name the kind | — |
| E2.3 | Bass notes | Hearing the lowest note of a chord, inversions | Play the bass note back | — |
| E3.1 | The home note | Hearing the tonic of a phrase | Play the note that sounds like home | — |
| E3.2 | Progressions by ear | I, IV, V, vi, ♭VII heard in a key | Name the numerals (T6.9 uses it) | Progressions in the player's songs |
| E3.3 | Melodies by ear | Short phrases of 3–6 notes in a scale | Play the phrase back (wait mode judges each note) | — |
| E4.1 | Transcribing a riff | Finding a riff from the song's audio, slowed down | Play along until it is right, then compare with the chart | Riffs from the player's library (charts hidden) |

Count: 10 theory units, 68 lessons; 11 technique units, 46 lessons; 4 ear units, 11 lessons; plus unit reviews.

Not planned now: a **Bass** course (root–fifth–octave, walking lines, slap and pop, muting). The user has no bass
experience to check it by, so it waits; lessons already work on a bass where they make sense.

## 5. New figures and views

- **Fretboard map** (on `Gui.Fretboard`): any range of frets, dots with labels (note name, degree, interval, finger),
  highlighted roots, shapes outlined (a CAGED or pentatonic box), animated stepping for "climb the string". Mirrors
  for left-handed, follows string count and tuning.
- **Interval figure**: two dots and the half steps counted between them.
- **Scale strip**: a scale as steps (W W H …) and degrees.
- **Key wheel**: the circle of fifths with the key's chords and numerals.
- **Rhythm strip**: beats and subdivisions with the notes on them; the player's hits drawn under it, early/late.
- **Chord box** exists (`Gui.ChordDiagram`); gains degree labels.
- **Highway in lessons**: a scale given by the lesson (not the passage's), degree labels on scale outlines, a target
  pitch for bends (§6), numerals forced on.

## 6. Hearing a technique, and telling the player how it went

Today `PartSynth` (Karplus-Strong) follows bends and slides; every other technique sounds like a plain pluck.

1. **Synth techniques**: palm mute (damped, darker, shorter), dead notes (a pitched-less click), natural harmonics
   (the node's partial), pinch harmonics (a high partial over a weak fundamental, best through a driven tone),
   vibrato, tremolo picking, taps (softer attack, no pick noise), let ring vs staccato. Each through the seat's tone
   (`PartAudition`).
2. **Right and wrong**: each technique lesson's Listen step plays the good version and one or two usual mistakes
   (palm mute too far in: no pitch; too far out: not muted; a bend a quarter tone flat; a pinch that misses into a
   plain note; uneven tremolo), so the player can tell them apart by ear.
3. **Your take next to it**: the Try step records the DI (`TakeRecording`), and Listen plays the player's take and
   the example one after the other through the same tone.
4. **Measured feedback** (new checks on the detection thread, from the existing spectrum):
   - bends: the pitch reached, in cents from the target, drawn live as a meter on the highway;
   - vibrato: rate (Hz) and width (cents), and how even;
   - tremolo picking and alternate picking: evenness of the onsets (spread in ms);
   - palm mute: brightness and decay against the same note open (from the guitar calibration);
   - pinch harmonic: whether a high partial dominates the attack.
   These say "a bit flat", "uneven", "not muted", not a hard pass/fail, until they are measured on the user's takes
   like detection was.

**One synthesizer for everything** (§9 D5): the techniques go into `PartSynth` itself, not a lesson-only copy, so the
song tones' Listen, the technique tour (`--synth`) and the lessons all get better together. No recorded examples.

## 7. Check out X in song Y

**`LearnIndex`** (AppCore, its pieces in Game): one pass over the library, in the background after the scan, per song,
part and section:
- key and section keys (`SongKeys`); scales of passages with their root, frets and length (`ChartTheory.Phrases`);
- chords with kinds and numerals, progressions per section as numerals (key-free: "I V vi IV") (`ChartTheory`);
- technique counts and how dense they are per section (`Technique` flags, `Note.Stroke`, bends by size,
  unpitched slides, harmonics), rhythm patterns (gallops, triplets, time signature changes, tempo);
- tuning, capo, cent offset, whether the song has audio, notes per second and fret span (difficulty).

Kept in a cache file next to the library's (keyed by file size + write time like `SongLibrary`'s), so only new or
changed songs are read again. ~875 songs: the build time is measured before deciding how it runs (a first-run
cost of minutes is fine in the background, not in front of the player).

**Queries**: each lesson names what it looks for, e.g. `Scale("minor pentatonic")`, `Technique(PinchHarmonic, ≥ 4 in a
section)`, `Progression("I V vi IV")`, `ChordKind("maj7")`, `KeyChange`, `Tuning(DropD)`, `Capo`, `Meter(6/8)`.
A match is a **section of a part**.

**Ranking** (all local, nothing leaves the machine):
1. How much the section is about it (share of its time, count of the technique, the passage's length).
2. Playable now: the gear's tuning (or one string away), difficulty near what the profile already plays well
   (`ProgressStore`), the song has audio.
3. Taste: artists and songs the profile played most and recently; a mix of known songs and one not played yet.
4. Variety: one section per song, different artists in the first three.
5. Confidence: only labels the theory code is sure of (a scale that fits well, a key that isn't a coin toss).

**Wording** is built from the match: "E minor pentatonic in the solo of *Rock You Like a Hurricane*", "I–V–vi–IV in
the chorus, in D", "12 pinch harmonics in the bridge". Confirm opens the song in **practice** with the stretch on that
section (its pickup run in front), at 80 % speed for a hard one, with the lesson's view forced on (§1). Leaving it
comes back to the lesson.

The Learn screen also uses the index for the lesson card's preview.

**The other direction** (built 2026-12-16): the song page lists what a song and its sections ask for, with the lessons.
A `LinkQuery` names its `Subjects` (a technique, a chord kind, a scale, a progression) apart from its threshold: a lesson
looks for a good example, a song needs the lesson for one palm mute. `LessonsAbout` reads the queries the other way
round: the lesson about little else comes first, then the path's order; power chords count as the degrees they stand
for. `SongLessons` (AppCore) picks the first one not done. A new lesson with links is found from the songs by itself;
what has none is listed in `SongOutlineTests.What_has_no_lesson_is_known` (slap and pop).

## 8. How lessons are made

- **`RiffRind.Learn`** (new project, between Game and AppCore; ADR 0018 when built): the lesson model (course, unit,
  lesson, steps), exercise generators (a scale in a key from a fret, a chord change drill, an interval quiz…) that
  produce a `Song` for the gear's instrument, tuning and handedness, quiz generators, the queries for §7.
- **Lessons are C# definitions** with a small builder, not JSON (§9 D6): exercises are computed per tuning
  and randomised, which data files would need a language for. Texts go in the string table (`Strings`), so wording
  can be changed without touching the logic.
- **`LessonProgress`** per profile (`progress/<profile>.json` grows a `Lessons` part): step reached, best and last
  exercise score in percent, quiz results per question kind (so the unit review asks more of what went wrong), when
  last done.
- **The theory library grows with it** (`RiffRind.Music`): 7♯9, 7♭9, 11, 13 in `ChordQuality.All`, melodic minor,
  phrygian dominant and locrian in `Scale.All`, intervals as a type, CAGED and pentatonic box shapes for any tuning,
  harmonising a scale, transposing. Song labels (`ChartTheory`) pick the new kinds up where they fit.
- The technique tour (`tools/RiffRind.TechniqueTour`) becomes the first technique lessons' exercise source and is
  kept as a test chart. (Retired in cleanup 3: the P lessons replace it, `Takes --synth` makes a perfect take of any chart.)
- Tests: generators against tunings (6/7/8 strings, bass, drop, left-handed), quizzes' answers checked by the theory
  code, the index's queries on synthesized songs; stills of each figure in `tools/RiffRind.Shots --only learn`.

### Milestones

| L | Scope | Content | Check by the user |
|---|---|---|---|
| L1 | Learn screen, lesson screen with Read / Watch / Try, fretboard map, forced view settings, lesson progress | T1.1–T1.3, P1.1–P1.6 | The format: do the steps and texts feel right? |
| L2 | Quizzes answered by playing or choosing (ear quizzes included), rhythm judging, the rest of the figures | T1–T4, P2, P3, E1, E2.1 | A beginner (the user's first outside user?) goes through stage 1–2 |
| L3 | `LearnIndex`, queries, ranking, Check out → practice | Links on all lessons so far | Are the suggestions right and wanted? |
| L4 | Technique sounds in `PartSynth`, right/wrong examples, your take vs the example, measured feedback (§6) | P4–P9 | By ear with the guitar (also the tour and song tones' Listen) |
| L5 | Reference (dictionary, scale explorer, key wheel) | T5–T7, E2.2–E3.3 | Stage 3–5 |
| L6 | Advanced | T8–T10, P10, P11, E4 | — |

Each L is its own branch, checked before it is merged, like the A and P milestones.

## 9. Decisions (the user, 2026-11-28)

| # | Question | Decided |
|---|---|---|
| D1 | More courses? | **Ear**: yes, a course of its own (§4) and quizzes in the theory lessons. **Bass**: not now, noted for later (no bass to check it by) |
| D2 | Locked lessons? | **All open**: some players are complete newcomers, some have gaps. The path only drives Continue; a unit review can be taken any time |
| D3 | Scale shape system | **CAGED first**, 3-notes-per-string in T10.1 |
| D4 | Standard notation? | **No**: tab, highway and rhythm strips only |
| D5 | Technique sounds | **The existing synthesizer** (`PartSynth`), improved in place so the tour, tone tests and lessons all gain. No recorded examples |
| D6 | Lessons as code or data? | **C# definitions**, texts in the string table |
| D7 | Several seats | **One player** per lesson (chosen on the lesson card) |
| D8 | Note names | **English only** (B, B♭) |
| D9 | Forced view settings | **Forced where relevant to the lesson**, whatever the profile says (scale patterns most of all: burning the pattern in is the point), with the "Lesson view" chip |
| D10 | Scoring | **Raw percent only**, no stars or grades until M10's real scoring |
| D11 | Curriculum | **Fine as a first pass** |
| — | Gaps in the theory code | Expected: the theory library grows as needed (§8) |

## 10. L1: what was built (2026-11-28)

Branch `l1-lessons`, [ADR 0018](adr/0018-lessons.md).

- **Main menu → Learn** (`LearnScreen`, `--screen learn`): Continue (the next lesson of the path not done), the units
  with their course and how many lessons are done, the unit's lessons (✓ and the best score, "started", "later" for
  those not written), the lesson card (unit, minutes, summary, best/last score, the player when several play, Start /
  Go on where you left it).
- **Lesson screen** (`LessonScreen`, `--screen learn:<id>[:<step>]`): the steps as chips over the top, Previous / Next /
  Finish at the bottom. Read: words left, figure right, "Hear it" plays the figure through the seat's tone and lights
  the dot or tab column sounding. Watch: plays by itself; Stop / Again. Try: "Wait for each note" (on at first) and
  Play it; the score afterwards in the footer ("12 / 20 (60 %) · go again: slow is fine."), kept when the notes were
  judged. Tool: opens the tuner. Back stops what plays, else leaves; the lesson opens again on the step reached.
- **Content**: T1.1 Strings, frets and tab · T1.2 The musical alphabet · T1.3 Notes on the two lowest strings (renamed
  from "low E and A": on a 7-string or in drop D they are other strings) · P1.1–P1.6. Their exercises force fret
  numbers and switch the theory labels off (a key label over a fingering drill only confuses); P1 forces the ghost
  hands, P1.4 the finger numbers, T1.1 and P1.6 the tab.
- **Figures**: the neck (`Gui.Fretboard`) with dots (note names, frets, fingers; gold for the marked ones, dim for
  the in-between ones), a line of tab. `Gui.Paragraph` wraps text.
- **Checked here**: tests (`RiffRind.Learn.Tests`: every lesson on every test instrument, texts, the path;
  `LessonTests` in AppCore; `ClicksTests` in Game), stills of every step kind with the user's configuration copied
  (drop D: the lessons say "the low D string"), a try started by a scripted key (judged, 0 / 20 with nobody playing).
  **Not heard or played with a guitar.**

For the user to check: the format (are the steps, texts and figures right for a beginner?), Watch through your tone,
a Try in wait mode and in time.

## 11. L2: what was built (2026-11-28)

Branch `l2-quizzes` (on `main` after L1 was merged). **Not yet checked by the user; nothing heard or played with a guitar.**

- **Quiz step** (`QuizStep`, `Quiz`, `Question`, answers `PlayNote` / `PlayChord` / `Choose`): questions are made when
  asked (`Quiz.Ask(random, index)`), new ones each time. `QuizRun` (AppCore) runs them: a note is judged by the
  tuner's analysis on its own tap (`NoteListener`, never mutes the output, a note counts after 120 ms steady), a chord
  by `ChordListener` (root and kind, any voicing); a ringing answer doesn't answer the next question. A question counts
  when right the first time; a wrong played answer says what was heard and keeps the question; "Show the answer"
  draws where it is (a neck dot or a chord box). Ear questions play their sound by themselves. Passed at 80 %, the score
  goes into the lesson progress like a try's.
- **Rhythm judging**: a try in time ends with the mean offset (early/late, ms) and the spread of its hits
  (`LessonRun.LastTiming`). Not yet: the player's hits drawn under the rhythm strip (§5).
- **Figures**: `ChordFigure` (boxes side by side, the sounding one lit; on a bass a standard guitar's shapes, said in
  the lesson), `RhythmFigure` (beat grid, counting "1 e & a"/"1 trip let", strokes, rests). A figure's sounding mark
  counts attacks, so chords light one box each.
- **Builder**: `ChartBuilder.Chord` (by shape or by `ChordSymbol`, the easiest fingering for the tuning; a bass plays
  the root), `LessonBuilder.Quiz`/`Ask`/`Shared` (texts many lessons share: interval names, "Higher"),
  `Sound(chords)`/`Together`; `LessonContext.Fingering`/`Lowest`/`OctaveUp`; `Text.Of` for literal options (note and
  chord names). Content helpers in `Lessons/Common.cs`.
- **Content**: T1.4–T1.6, T2.1–T2.7, T3.1–T3.6, T4.1–T4.8, P2.1–P2.6, P3.1–P3.9, E1.1–E1.4, E2.1 (with L1: 53 of
  125 lessons). Everything is worked out per tuning: positions by pitch, interval shapes on the first pair of strings a
  fourth apart, the B-string shift only where a pair is a third apart, power chords as one finger in drop tunings.
- **Tests**: every quiz of every lesson on every context, 20 seeds: options distinct and in range, the place shown for a
  note plays that note, a chord's box plays only chord tones, prompts worded and filled; one wording per text key across
  instruments; frets within 15, count-in a bar of the lesson's meter.

What to check: a beginner through stage 1–2 (§3); whether chord answers are heard reliably by `ChordListener`
(strummed open chords, barres, power chords through a driven tone); whether note answers react quickly enough.

**First round of the user's feedback (2026-11-29, intervals lesson):** Hear it was silent in quizzes, including ear
questions' own first play: a `PartAudition` render reaches the engine only when `Playing` is polled, which only Read
steps did; the lesson screen now polls it every frame. A wrong played answer no longer swaps the question's neck for
the answer's (the root vanished, so the hint read as a new question): the question's figure stays, and "Show the
answer" draws the answer on it as a white dot (`DotKind.Answer`) beside the gold root. Intervals below a fourth are
shown on the root's own string.

**Second round (2026-11-29):** Hear in quizzes was still silent for one-note questions: `PartSynth` jittered a note's
start by ±4 ms, and a note at the very start of the stretch (a lesson's first note) could land before it and be lost.
Notes now start no earlier than the stretch (fixes the first note of figures too; tested). The interval figures play
the lower note, then the upper one, then both together, on two strings when they share one.

## 12. L3: what was built (2026-11-29)

Branch `l3-links`, **not yet checked by the user**.

- **Facts** (`RiffRind.Learn/Index/SongFacts.cs`): per song, part and section (sections without notes left out, each
  keeps its index into the part's sections): key, meter, notes / single notes / chords, notes a second, fret range,
  chord names, the key-free numeral progression (repeats merged), chord kinds by suffix, scales of its phrases, and
  counts: bends, slides, octaves, arpeggiated notes, shifts, barre / open / slash chords, strums, up strokes,
  offbeats, sixteenths, triplets, gallops, plus the chart's techniques by name. Learn now references Game (for
  `ChartTheory`).
- **Measured** (`tools/RiffRind.Takes --index <folder> [count]`): the user's library is 874 files holding ~1,070
  songs. One thread: import 41 s, facts 10.5 s. In the app the index is built in the background on half the cores,
  each file read once for all its songs (reading a pack once per song took over 3 minutes): ~25 s the first time,
  then only new or changed files (by size and write time). Cache: `learn-index.json` beside `library.json` (~23 MB,
  read off the UI thread).
- **Queries** (`Index/Find.cs`): `Counted`, `Kind`, `Chords` (all of them in the section, fewer others is better),
  `Progression` (by degrees, any key), `Scale`, `Meter`, `EasyRiff`. Each gives a weight 0–1 and the words ("32 power
  chords"), shared texts `learn.common.link.*`.
- **Links** (`Lessons/Links.cs`): 24 lessons end with an "In your songs" step (`CheckOutStep`), appended by the
  catalog. None yet for tuning, intervals by ear, down/alternate picking (Rocksmith charts mark only up strokes).
- **Ranking** (`AppCore/LearnIndex.Find`): the gear's instrument only (bass parts for a bass, no chord queries on
  bass), parts with more strings than the gear left out; score = 2 × weight + tuned as the gear (1) or one string off
  (0.5) + audio (0.3) + played before (0.4) − speed over 6 notes a second − alternate arrangement. One section per
  song; the first three by different artists, one of them new to the player when all three were played.
- **Screen**: three lines ("32 power chords in the pre-chorus of Artist – Title") with part, tuning, audio, played /
  new and speed under each, More for the rest, "Still reading your songs" while it builds. Choosing one opens practice
  on that section (the pickup before it as usual), 80 % speed above 5 notes a second, the lesson's view forced over
  the profile's (`ShellContext.NextPractice` → `PracticeStart`, taken by `PlayScreen`); leaving the song returns to
  the lesson.
- **Plain first** (the user's feedback, 2026-11-29: a palm-muted verse of Rock You Like a Hurricane was offered for
  power chords): `SectionFacts.Extra` is the share of notes leaning on other techniques (palm mute, dead notes,
  legato, bends, slides, vibrato, harmonics, tremolo, tapping, slap/pop; not the query's own `Topic`), and
  `CheckOutStep.Plain` sets how much it counts per lesson: 1 in P1–P3, T1–T3, E1 (score − 2 × extra, speed counted
  from 4 notes a second), 0.7 in T4/P4/E2, 0.4 later. The concept on its own first; more around it as lessons advance.
- The link list scrolls (More could overflow the screen).
- **Hear it matches the words** (the user's report, 2026-11-29: the arpeggio figure strummed). All figure sounds were
  listed next to their texts and checked: P3.9 now picks each chord string by string (`ArpeggioSound`); T2.3 plays
  pattern 1 then 2, and patterns 3 and 4 got sounds (`StrumSound`); P3.5 plays the pattern over G, D, Em, C; T2.5's
  off-beat and push examples play against a pulse on the low string (`PulseSound`; before, "off the beat" played on
  the beat); T2.7's 6/8 plays all six eighths, ONE and FOUR low; T3.1 plays C to G as its text says; T3.6 plays the
  third and then its turned-over sixth; T4.1 stacks C, E, G one by one, then together. `Figure.MarkTimes` says when
  each mark sounds where it isn't one mark per attack, so the right box or beat lights.
- Not yet: the lesson card preview from the index, taste beyond "played before", confidence.

## 13. L4: what was built (2026-11-29)

Branch `l4-techniques`, **not yet checked by the user; nothing heard by ear**.

- **Synth techniques** (`PartSynth`, so the song tones' Listen and `--synth` gain too): natural harmonics ring pure
  and long (a heavy loop filter: only the node's partial stays; at any fret, so a tapped harmonic is a harmonic 12
  frets up), pinch harmonics squeal the 3rd partial over a weak note, tremolo-picked notes become picks at 13 a second
  a little off the grid, staccato stops a note after 0.12 s, accents are louder, palm mutes ring 0.6 s (was 1.5),
  palm mute plus dead note is "choked" (the heel too far in), a note tied from the one before it (`LinkNext`, a
  slide's landing) goes on without a new pick. Tests measure each (`PartSynthTechniqueTests`).
- **Listen steps** (`ListenStep`, `LessonBuilder.Listen`): the right way and its usual mistakes, a button each with a
  green or yellow mark, played through the seat's tone. Mistakes are written as charts (a bend 1.5 instead of 2, a
  palm mute with the dead flag, a hammer-on with it, jittered tremolo picks, vibrato written as a wobbling bend).
- **Your take** (`LessonRun`, `LessonTake`): every try is recorded by the detection (its take recording, into
  `<config>/takes/lesson.wav` + sidecar, overwritten each try); after it, "Hear your take" plays the DI from the
  first note through the same tone (`PartAudition.Play(samples)`), "Hear the example" the synthesized chart.
- **Measured feedback** (`RiffRind.Analysis.Technique.TechniqueMeter`, offline after the try, notes mapped through
  the take's anchors): bends' top (90th percentile of the pitch) against the target in cents; vibrato's rate, width
  and evenness around a moving centre; tremolo's picks a second and gap spread (own pick finder on a 5 ms envelope;
  `OnsetDetector` doubled on repicks); palm mutes' ring (0.15–0.35 s against the first 80 ms) against the try's open
  notes; pinch harmonics squealed when the 3rd–5th partial is 1.5× the note. Words in `TakeFeedback` with first-guess
  limits (bends ±20 cents, tremolo spread 12 ms, mutes under 0.6 of open). Tested on the synth with known answers.
  Not yet: the live bend meter on the highway (§6.4 first bullet).
- **Content**: P4.1–P9.4 (22 lessons; P8.3 has no try, charts don't mark tapped harmonics), each with a Listen step;
  P7.1 has an ear quiz (where was the heel?); song links for all but P8.3 and P9.4. Every example sound was listed
  next to its words and checked (the rule from L3).

## 14. L5: what was built (2026-11-29)

Branch `l5-reference`, **not yet checked by the user; nothing heard by ear**.

- **Reference** (`ReferenceScreen`, Learn → Reference, `--screen reference[:chords|scales|intervals|keys]`; content in
  `RiffRind.Learn.Reference`, shared with the lessons): a chord dictionary (any root and kind, up to four fingerings
  in the gear's tuning, the chord's notes over the neck; on a bass only the notes), a scale explorer (eleven scales,
  whole neck or one of five shapes, degrees or note names, the scale strip), an interval map around any note, keys
  (the circle of fifths with the key's chords and numerals, signature, relative key, its sevenths). Everything sounds
  through the first seat's tone.
- **Theory** (`RiffRind.Music`): `Harmony` (a key's scale spelled with each letter once, its triads and sevenths,
  numerals both ways, signatures, the circle of fifths, transposing; notes outside a key spelled as borrowed (♭) in
  major, raised (♯) in minor), `ScaleShapes` (the five pentatonic boxes, two notes a string, and the five CAGED shapes
  of a seven-note scale, the box plus its two other notes, for any tuning; six-note scales build on their pentatonic).
- **Figures**: `KeyFigure` (the circle of fifths, the key's chords lit with their numerals, the sounding one
  brightest) and `ScaleFigure` (notes to the octave, degrees, W/H steps). `LessonFigures.Sounding` is shared.
- **Content**: T5.1–T5.10, T6.1–T6.9, T7.1–T7.6, E2.2, E2.3, E3.1–E3.3 (30 lessons). Scales are rooted where the
  lowest string has the root at fret 0, 3 or 5, so the same lesson works on any instrument. Quizzes are answered by
  playing (a degree, a chord from a numeral, the home note, a bass note, a melody note by note) or by choosing (keys,
  numerals, cadences and progressions by ear). Every sound was listed next to its words and checked.
- **Links**: scales (major, pentatonics, natural minor, blues), progressions by numerals (I–IV–V, the 12-bar's
  V–IV–I, i–VI–VII, the four pop progressions, ♭VII), and from the index's new facts: key changes, capo, tunings
  (`SectionFacts.KeyChange`/`Capo`/`Tuning`, cache version 3, rebuilt once).
- A text key worded twice in one lesson now throws when the string table is built (two T5.2 steps had the same name).
- Not done: the highway's scale outlines with the lesson's own scale and degree labels (§1; exercises play the scale,
  so the passage is named by it anyway), backing loops and drones (a run ending on the home chord instead), links for
  "the player's most played key" (T5.3), cadences (T6.8) and taste (T6.9), a capo try (charts carry no capo).

## 15. L6: what was built (2026-11-29)

Built on `l6-advanced` and merged at the user's request **without their check** ("we'll refine it later"; a user
and they will go through the lessons together). **Nothing heard by ear.** With L6 every lesson of §4 is written:
125 lessons, plus a review per theory unit.

- **Content**: T8 (seventh chords and beyond: 7/maj7/m7, ø7/°7 in a minor ii–V–i, a key in sevenths, 6/add9/sus,
  9/11/13 and what to leave out, voicings (shells, triads on string sets, drop-2) for one progression in three
  places, 7♯9/7♭9), T9 (modes: each in a 3-notes-per-string shape over a drone or its chords; harmonic minor with
  phrygian dominant, melodic minor), T10 (3NPS shapes joined, arpeggios over backing chords, a try with the 3rd of
  each chord on the downbeat, one box vs following the changes, reading a whole song with the labels off), P10
  (tapping, fret-hand tapping, three-string sweeps, whammy: charts don't mark the bar, so it is Reads and a Listen with
  bends standing in for dives, saying so; since 2026-12-07 the bar comes from Guitar Pro tabs and the lesson uses it,
  `docs/whammy.md`), P11 (p-i-m-a, Travis picking, pinch; ghost hands off, they only hold a
  pick), E4.1 (transcribing: a riff from the player's songs that have audio opens in practice at 70 % with the notes
  hidden, `LessonView.HideNotes`; the score still counts; the pause menu's "Show the notes" compares). Stage 6 is on
  the path. Chord-kind quizzes answered by playing stay with `ChordQuality.Common` (what the listener can hear); the
  rarer kinds are asked by ear and by note names.
- **Theory**: `ChordQuality.All` gained m9, maj9, 7♯9, 7♭9, 11, 13 (fingerings may leave out the 9 and 11 of a 13,
  the 3 and 9 of an 11: `ChordFingerings.MayLeaveOut`); `Scale.All` gained melodic minor, phrygian dominant, locrian
  (also in the Reference). `ScaleShapes` builds a scale that holds neither pentatonic on its own five notes nearest a
  pentatonic's places (locrian's boxes had a natural 5 before). The song index is rebuilt once (cache version 4).
- **Highway in lessons** (§5): a part can say its scale (`Track.Scale`, `ChartBuilder.Scale`): its passages are named
  by it, not by the scale found in the notes; scale outlines carry their degrees (`ViewOptions.ScaleDegrees`, forced
  by the scale lessons, Profiles → Highway look → "Degrees on the scale outlines").
- **Backing** (§4's T5.5, T5.8, T9, T10): `ChartBuilder.Backing` (chords) and `Drone` (the root once a bar) build
  `Exercise.Backing`, a track heard under Watch (through the tone, with the click) and Try (mixed into the click
  WAV, dry), never judged. T5.5 runs over a drone, T5.8's boxes over i–♭VII–♭VI–♭VII.
- **Capo**: `ChartBuilder.Capo`; T7.4 has a try with G, C and D shapes at capo 2 (the highway counts frets from the
  nut; there is no capo drawn).
- **Live bend meter** (§6.4): a try of a chart with bends opens a pitch listener (`NoteListener.Midi`) and
  `LessonRun.Bend` measures the bend sounding now against its target; the lesson screen draws "Bend: a whole step ·
  push further" with a needle over ±50 cents, green within 15.
- **Reviews**: every theory unit ends with `<unit>.R` (`Lessons.Review`): 12 questions drawn from its lessons'
  quizzes for the player's instrument, each kind weighted 1 + 3 × how often the player missed it; T2 (played, not
  quizzed) asks note values and bars instead. Not on the path.
- **Quiz results per kind** (§8): `Question.Kind` (the quiz step's title key unless the question says),
  `QuizRun.Tally`, `ProgressStore.RecordQuiz` into `ProfileProgress.Quizzes`, read back as `LessonContext.Misses`.
- **Lesson card**: the Learn screen's card lists the lesson's first two song links.
- **Links** added: T5.3 (keys, the player's songs first), T6.8 (V–I, IV–I, V–vi), T6.9 (common progressions), T8,
  T9 (modes by scale), T10.1/T10.2/T10.4 (approximate), P10.1–P10.3 (taps; sweeps as fast arpeggios), E4.1.
- **Stills**: `tools/RiffRind.Shots --only learn [--lesson T8]` runs the app with `RIFFRIND_STILLS` (every step with a
  figure, one still each, scratch configuration) and writes `learn/*.png` + `learn.html`.
- Not done: links for P8.3 (tapped harmonics), down-picking and alternate picking (charts don't mark them), fret-hand
  taps apart from taps (the index counts them together), P11 (no chart flag); a try for tapped harmonics; ghost
  hands for fingerstyle; the bend meter's limits and the take measurements are first guesses until measured on the
  user's takes.

## 16. Chords fingered as a lesson changes them (2026-11-29)

The user: E to Em in practice lifts the index, but the lessons' ghost hand re-fingered the whole chord, although the
texts say the change is one finger. The cause: each chord was asked of the chord book alone, and the book always puts
the index on the lowest fret (Em 1-2). Now every lesson's chords are fingered as a set (`ChordVocabulary`,
`LessonContext.Chords`): `Lesson.Build` builds the lesson once to learn which chords follow which in its charts
(`ChartBuilder.Chord` with a `ChordSymbol` reports them), then again with each chord's fingers chosen by
`ChordFingerings.Together` (every way a hand can hold the shape, `ChordFingerings.Ways`, the book's first; per change
a note kept under the same finger costs nothing, one moved 1, one put down or lifted ½; each distinct change counts
once; another way than the book's costs a little, the little finger and a finger lying across strings more). Boxes,
exercises, quizzes' shapes and the ghost hands of the lesson then agree: T4.2 plays E 2-3-1, Em 2-3, A 2-3-4, Am
2-3-1; a chord no change asks for keeps the book's fingers (D 1-3-2, G 2-1-3, C 3-2-1). `Common.Shape` goes through
the context like `ChartBuilder.Chord`.

Also: lesson charts no longer get a made-up hand position at fret 1 when the lesson sets none (it pulled every note
of T3's interval exercises onto the little finger); T1.4 writes the octave shape's fingers (1 and 3, 4 across the
B string). `tools/RiffRind.Takes --fingering lesson:<id>[:<step>]` and `tools/RiffRind.Shots --song lesson:<id>[:<step>]`
list and shoot a lesson's exercise (its first Watch step, or step number `<step>`).

## 17. Lessons and other instruments (cleanup 4)

From [cleanup-4.md](../work/milestones/cleanup-4.md) and [ADR 0019](adr/0019-instruments.md):

- A lesson is built for a `LessonContext`: the instrument's word, the instrument its sounds are made on, a
  comfortable pitch, a chart written in pitches (`ChartBuilder`: `Play`, `Chord`, `Scale`, `Backing`, `Drone`).
- `Learn.Guitar.GuitarContext` adds the tuning and the hand, and `GuitarChartBuilder` strings, frets, fingers and
  techniques. A guitar lesson asks for them with `b.Guitar`.
- A lesson says who it is for: `Lesson.For` (a kind of instrument; null: any). **Only E1.1 is for any instrument so
  far.** The others speak of strings, necks and chord boxes in their words, figures and answers, and are the guitar's.
  When they are reviewed with a user, the ear and rhythm lessons are the ones to rewrite on pitches.
- The Learn screen offers the lessons of the seat's kind of instrument; progress is kept per kind (`guitar/T1.1`).
- `AnyInstrumentTests` builds every lesson for any instrument on a context without a guitar.

