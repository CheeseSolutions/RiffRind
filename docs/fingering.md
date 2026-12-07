# Fingering 2: how both hands are planned and played

Asked for by the user (2026-12-01): treat finger placement as a greenfield project. Research how guitarists choose
fingerings and how a real hand carries them out, for both hands (fingerstyle included), and rebuild the planners and
the hands' motion on that, on top of the anatomical hand of [ADR 0020](adr/0020-anatomical-hand.md). Decisions:
[ADR 0021](adr/0021-fingering-2.md). The plan, its order of work and what is built so far: the last section.

Sources are marked: **[R]** read in the original, **[F]** read through a summarising fetch, **[S]** a search
snippet only, **[EST]** no source, an estimate to tune by eye. Nothing marked [S] or [EST] is a fact.

## 1. Before (the old planner, measured 2026-12-01)

The sample is `tools/fingering-sample.txt` (15 songs of the Rocksmith library, every 60th, with Hurricane and Wanted
Dead or Alive as PSARC and Guitar Pro): `tools/Fretbuzz.Takes --fingering --sample tools/fingering-sample.txt --score`
plans every part blind (no chart fingers, hand positions or shapes) and measures it (`FingeringReport`).

| Measure | Sample | Hurricane lead |
|---|---|---|
| Fingers as the chart's | 80.84 % of 38 884 | 98.56 % of 836 |
| ... single notes | 61.7 % of 1 330 | none marked |
| ... notes struck together | 81.8 % of 37 142 | 98.9 % of 815 |
| ... bends | 84.9 % of 106 | 100 % of 15 |
| ... hammer-ons and pull-offs | 49.7 % of 306 | 50 % of 6 |
| A finger per fret from the chart's hand position (notes without a marked finger) | 70.15 % of 22 024 | 65.61 % of 506 |
| Hand within a fret of the chart's | 94.68 % | 99.03 % |
| Shifts per 100 notes | 7.0 | 14.0 |
| ... with a guide finger | 68.0 % | 56.9 % |
| ... over an open string or a pause | 18.6 % | 25.0 % |
| Finger travel | 10.6 mm a note | 18.5 mm |
| Hops (a finger to another string's other fret within 0.25 s) per 100 notes | 1.12 | 0.67 |
| Repeated figures fingered alike | 82.8 % of 15 790 | 71.4 % of 213 |
| Technique violations | 7 | 0 |
| `--check` faults (sample) | 94 | |

Hands on Hurricane's lead (`tools/Fretbuzz.Shots --song --check`, Hands 4's last state): 0 passages with a finger out
of shape, 1231 frames where the hand jerks, 164 where a joint snaps, the palm never in the neck, free fingers 1.51
units and 3.03 turns a second.

**What the old figure hid.** Rocksmith charts mark fingers on chords and held shapes; single notes carry almost none
(1 330 of 38 884 in the sample, none in Hurricane's lead). "98.6 % on Hurricane" was the agreement on its chords
and double stops. For lines the only reference is the chart's hand position (the anchor): a finger per fret from
there is Rocksmith's convention, and the old planner follows it for 70 % of such notes. That measure is a
convention, not what a player was seen to do (a rock player's 1-3 box counts against it), so it is read beside the
others, not maximised alone. Experts agree with each other on the finger about two times in three (Radicioni &
Lombardo 2005 [R]): no agreement figure has 100 % as its ceiling.

## 2. Choosing fingers: what is known

**What makes a fingering hard.** Heijink & Meulenbroek 2002 [R] (six professional classical guitarists, 5 notes a
second): moving the hand is the strongest complexity factor, the finger span second, the place on the neck weakest.
Asked for the easiest fingering, players moved the hand in 2 of 31 cases, by one fret both times, and nearly all
stayed inside four frets. Joints are kept mid-range.

**Cost models that were published.**

| Source | What it gives |
|---|---|
| Radicioni & Lombardo 2005 [R] | Chords as constraints: fingers ordered by fret; the most frets between a pair of fingers (1-2: 2, 1-3: 3, 1-4: 4, 2-4: 3, 3-4: 1; their 2-3: 0 was too strict, and spans should shrink with the fret's width); only the index barres. Their top choice was the expert's 66.6 % of the time; experts agreed with each other 67 % on fingers, 97 % on string and fret. |
| Radisavljevic & Driessen 2004 [R] | A dynamic programme over hand states with a static cost per state and a cost per transition (frets a finger travels, a finger going from used to unused, frets between fingers, open strings); weights learned until the human's path is the best one. Styles need different weights. |
| Hori et al. 2013, 2016 [R] | The hand's move costs less with more time (a Laplace distribution in the index finger's change of fret, as wide as the time between notes); string changes cost; finger weights 0.35 / 0.30 / 0.25 / 0.10 (index to little). Minimising the hardest single move as well as the sum avoids the pinky and string changes. |
| Grozman & Norman 2013 [R] | Teachers' rules: a shift costs a fixed amount plus an amount per fret, less over an open string or with a guide finger; the same finger on consecutive notes of different strings is heavily penalised unless it is a barre; the next finger on the next string at one fret; middle to ring costs (the least independent pair); short notes make hard moves harder. Their main failure: looking one note back. |
| Tahon 2017 [R] | Distances between fingers in centimetres, a comfortable and an absolute range (cost 5 and 100 outside them); pinky 0.25; a finger staying on its string is rewarded. |
| Bontempi et al. 2024 [R] | What a technique needs: a hammer-on a lower finger (or an open string) on the string; a pull-off the lower finger already down; a slide one finger on one string; per-finger bend limits; the same finger on consecutive notes only at one fret (a barre) or on one string (a slide). Lead playing prefers frets 5 to 12. |

**What teachers say.**

- *The hand's frame*: a finger per fret; a fifth fret by stretching the index or the pinky. Three notes on a
  string: half step then whole step 1-2-4, whole then half 1-3-4, two whole steps 1-2-4 stretched [S].
- *Shifts*: cheap with a **guide finger** (the same finger stays on its string through the shift, at full, light or
  no pressure: Niedt [F]), on an open string, a rest or a long note. Going up is easier than going down [F]. A finger
  can be planted on a silent string before a shift to guide it.
- *Chord changes*: a finger that stays on its string and fret is kept (a common finger); fingerings are chosen for
  the next chord (G as 3-2-4 before C [S]); an A shape takes a ring-finger barre; power chords 1-3-4 or a 1-3 barre.
- *Legato*: every finger of a pull-off group is down before the slur starts [F].
- *Bends*: the ring finger, the middle (and index) behind it on the string; an index bend pulls toward the floor
  [S]. Vibrato likewise.
- *One fret, neighbouring strings*: rolled with one finger in a line, a small barre when both must ring [S].
- *Runs of sixths or thirds along a pair of strings*: one finger stays on its string as the guide, the other note
  takes the finger its fret asks for ("Fret all of the intervals with your second finger on the lower of the two
  notes": Guitar World [F]). Wanted Dead or Alive's intro is this: "keep middle finger on G string the whole riff
  through and alternate ring finger and index for the small E string" (tabs4acoustic [R]).
- *Repeated figures* are fingered alike each time; one-note-back costs vary them arbitrarily (Grozman's failures).

**Rock against classical.** Rock players put the ring finger where the pinky would go, most of all high on the
neck ("you might find it easier to use your ring finger instead of your pinky finger on the higher frets", Guitar
River [R]); bend; roll; hook the thumb over the neck and fret or mute the low string with it; play lead between
frets 5 and 12. Classical players use the pinky fully, prefer low positions (17 of 31 in Heijink), never fret with
the thumb, and are divided on holding a chord under an arpeggio (hold and let ring) or preparing each finger (Niedt).

## 3. Carrying a fingering out: what is known

- **When a finger lands**: 35 to 65 ms before its note (Heijink & Meulenbroek [R], read from the figure), longer
  high on the neck and after a change of string. Harder passages start the left hand about 25 ms earlier.
- **Where in the fret**: 4 to 16 mm behind the wire; the index furthest from it, the little finger closest,
  closer high on the neck and with a small span [R].
- **How long a finger stays**: fingers not needed for the next chord stay down while the others prepare it;
  notes shared by two chords are held; a pull-off's lower fingers are down first (Niedt, Classical Guitar Corner
  [F]). Released fingers keep touching the string rather than lift [S]. Hover about 13 mm, never more than 25 [S].
- **Which lands first** in a chord: the bass note's finger, as it is heard first in a strum [S]; no measurement.
  20 to 40 ms between fingers is **[EST]**.
- **The thumb** (Niedt [F]): between fingers 1 and 2 or behind 2, passive; travels with the hand going up and may
  leave the neck by a few millimetres going down; slides between the bass and the treble side rather than lift; low
  behind the neck for barres; in high positions always touching something (the heel of the hand on the body). In
  rock: hooked over the top as a fulcrum for bends and vibrato, behind the neck for barres, stretches and scale runs
  [S].
- **Wrist and arm**: near neutral, never at the end of its range (Bosi 2017 [R]); flat for the treble strings,
  slightly arched for the bass strings; the elbow goes out or in to slant the fingers [F]. Across strings the arm
  rocks; **[EST]** fingers reach from the knuckle for a string or two, the arm moves the hand for more.
- **Bends and rock vibrato**: the wrist and forearm turn, the fingers keep their shape, supporters stay behind on
  the string [F]. Classical vibrato rocks along the string. No measured rates or amplitudes for guitar were found.
- **Bends over two strings** (added 2026-12-01 after the user's report on Hurricane's last bend; the first round
  of research had nothing on them and the plan gave such a bend no supporters). A double-stop bend is most often one
  finger, usually the ring finger, laid across both strings (Guitar Player, "String Bending: The One-Hour Workout"
  [S]; a finger per string is the other way: Premier Guitar, "Twang 101: Bending Double Stops" [S]); the middle and
  index line up behind it and push as for any bend [S]; both strings travel together and stay parallel [S]. A unison
  bend holds the higher string with the index, which stays put, and bends the lower string with the ring finger
  backed by the middle (MusicRadar, Guitar Player [S]); an oblique bend holds its still note with the ring or little
  finger. Built: a bending finger across strings gets helpers across the same strings; a finger busy until the bend
  starts joins a long bend when it is done. **[EST]**: when it joins (0.15 s after, if 0.4 s of bend remain).
- **Barres**: the index rolled about 30° onto its bony side, tight to the wire, the thumb low, the wrist dropped
  [S]; a hinge barre pivots at the index's middle joint [F]; small barres of two to four strings can guide a shift.
- **Not found** (all **[EST]** in the code): landing order in a chord in ms, a shift's speed profile, grip angles,
  lift heights of experts against novices, the mechanics of a flat finger sliding between harmonics.

## 4. The picking hand: what is known

**With a pick.**
- The base is alternate picking on the rhythm grid: down on the grid's beats, up between, the hand's pendulum kept
  going through rests, long notes and legato notes as strokes that miss the strings [S]. Hammer-ons, pull-offs, taps
  and slide targets are not picked.
- Overridden by, in this order: all downstrokes for palm-muted eighth riffs on the low strings (up to about 200 bpm:
  Master of Puppets is given as 200, 212 and 220 [S]); gallops down-down-up; economy and sweep picking on string
  changes (a stroke in the direction of travel, for runs of one note a string) [S]; rakes; tremolo (strict
  alternation). Pinch harmonics are downstrokes. Hybrid picking (pick and the middle and ring fingers) for double
  stops on strings that aren't neighbours and for wide skips [S].
- The pick's path is slanted so that it escapes the strings on one side: the last note on a string decides which
  (Grady, "The Four Fundamental Pickstrokes" [F]).
- Strums: a down strum plays the whole shape, an up strum mostly its three or four highest strings, lighter [S].
  The delay between strings was measured between 11 and 55 ms, a whole stroke between under 0.2 s and 1 s (Barbancho
  et al., ISMIR 2014 [R]).
- Execution: the pick lies on the side of the index under the thumb's pad, 3 to 13 mm showing (sources disagree
  [S]); single notes come from the wrist with some forearm rotation, strums from the elbow with a loose wrist,
  tremolo from the forearm or the wrist [S]; the heel rests on the bridge for palm mutes; low strings are plucked
  further from the bridge than high ones (Traube & Smith 2001 [R]). No stroke amplitudes were found: **[EST]**.

**Without a pick.**
- Classical home position (Niedt [F]): the thumb (p) on the three bass strings, i, m, a on strings 3, 2, 1; the
  whole set moves a string down for inner chords. Lines alternate i and m, never the same finger twice quickly;
  crossings keep the fingers uncrossed (lower to higher string: i then m); a where i-m would cross awkwardly; the
  little finger not at all [F]. Arpeggio patterns p-i-m-a, p-a-m-i, p-i-m-a-m-i. Free strokes by default, rest
  strokes for melody (Shearer for, Carlevaro against [S]).
- Travis picking: the thumb alternates two bass strings steadily, the fingers fill the treble; pinches of thumb and
  a finger on the beat [S].
- **Mark Knopfler** (Guitar Player 1984 [F]): "Thumb and first two fingers", anchored "with the back of my hand and
  my other two fingers"; the flesh of the fingertips; thumb and second finger often together (a pinch). Lessons [F]:
  the thumb on the lower string's notes, i and m on the two above; p-i-m rolls for fast runs; the thumb on every
  other note in fast sixteenths; hammer-ons and pull-offs fill in. No finger-by-finger account of a solo was found.
- Bass: i and m alternate, each coming to rest on the next lower string; going to a higher string the same finger
  rakes; the thumb anchors on the pickup or moves along the strings; slap is the thumb's side, pop the index or
  middle hooking under a higher string [S]. A pick in punk and metal.
- Execution (Niedt [F]): the wrist flat or slightly arched; the thumb to the left of the index (toward the neck),
  never behind it; strokes from the knuckle toward the palm, the thumb from its base; the flesh then the nail
  touches the string before the stroke, less so at speed. Plucking has three phases, preparation, pressure and
  release (Perez-Carrillo 2019 [F]); no durations or distances were found: **[EST]**.

**Which of the two**, when the chart doesn't say: no published classifier. The first rounds guessed (the
instrument, then the texture of the notes); since 2026-12-01 nothing is guessed (user's decision): every part is
played with a pick unless the fingers are chosen for it (section 10).

## 4b. Technique by technique: how it is played (second round, 2026-12-01)

Read after the user found that the first round had carried most techniques and the picking hand's posture over from
Hands 4 without looking them up. **[P]**: read on the page; **[SN]**: seen only in a search summary (page blocked);
**[INF]**: derived here, not read. Sources by short name; URLs in the list at the end of this section.

**Bends.**
- Finger: the ring finger most often; the middle with the index behind; the index alone ("brute strength", the thumb
  gives the counterforce, no helpers); the little finger hardest, with every spare finger behind it [P: GW-bend, GP-hour].
- Helpers: one or two fingers behind on the same string, kept together [P: GW-bend, GW-Timmons].
- Thumb hooked over the top edge as the anchor; the side of the index's knuckle pressed against the neck's lower edge
  is the fulcrum [P: GP-master, MR-bends, GW-bend, GW-Timmons].
- Motion: "an upward twist of the wrist"; the fingers keep their shape, "your wrist does the work" [P: GW-bend].
- Direction: go where there is room. Low E and A are pulled toward the floor, the others pushed toward the ceiling
  [P: GP-master]; Wikipedia has strings 6-4 down, 3-1 up; physics doesn't care [R: Grimes 2014]. Built: the two
  lowest strings pulled, the others pushed; a barre across two strings may pull (GP-hour: slips less) **[EST: pushed
  like its strings]**.
- Neighbours: the fingertip's pad lies angled, touching the lower strings as a mute; the index rests against the
  underside of the next lower string [P: MR-clean, GP-master]. Whether strings ride under or ahead of the tips: not found.
- Pre-bend: bent silently, then picked. Ending: held, vibrato, or released; silenced by loosening the grip without
  lifting [P: GP-hour, GP-master].
- Limits: 1-2 semitones common, 3-5 for the skilled; more mid-neck than at the nut [P: Wikipedia, Finger vibrato].
- Travel: no source gives millimetres. **[INF]** for a plain .010 string from Grimes' modulus: about 10 mm a half
  step and 19 mm a whole step at fret 12, 14 mm a whole step at fret 3, 9 mm at fret 1 (order of magnitude).
- Double-stop bend: a finger each or, more often, one finger across both; strings stay parallel; unequal bends with
  ring and little finger (Knopfler) [P: GP-hour, GP-master, GW-Knopfler].
- Unison bend: strings 2-3: ring bends G, index holds B; strings 1-2: index holds the high E, ring or little finger
  bends B; the index's string must not move. Oblique bend: the still note under the ring or little finger [P: GP-hour].

**Vibrato.**
- Rock: from the wrist (less often the forearm; Clapton from the elbow), the fingers only keep the string on the
  fret; the index's knuckle locked under the neck as the pivot; bass strings pulled down, the first string pushed,
  the middle ones toward the middle of the board [P: PG-vibrato, MR-vibrato, GW-vibrato].
- B.B. King: the index frets, the others fan out, the thumb lets go; the wrist rotates [P: GW-vibrato].
- On a bent note: release about a quarter step and re-bend; below the target, never above [P: GP-master].
- Classical: the fingertip rocks along the string within the fret, with the palm; sharp and flat [P: Wikipedia CGT].
- Rates: about 5 Hz typical for strings [R: Özaslan, citing Järveläinen]; three guitarists asked for slow/moderate/
  fast: 1.5-2.0 / 2.6-2.7 / 3.6-5.4 Hz, along the string at most 60 cents, across it wider [R: UFMG thesis].
  Teaching: three or four pulses a beat [P: MR-vibrato].

**Hammer-ons, pull-offs, trills.**
- Hammer: from about an inch above, working toward half an inch, from the knuckle; speed, not power; the lower
  finger keeps pressing [SN: Total Guitar, Sweetwater; P: Wikipedia CGT].
- Pull-off: not lifted: pulled away sideways, toward the floor, so the string is plucked, not bent out of tune; the
  lower finger already down [P: fretjam; SN: GW].
- Hammer-on from nowhere: a fret-hand tap leading a string change [P: MR-tapping].

**Slides.** Contact kept, pressure eased so the finger glides, pressed again on arrival; the thumb stays if the
slide is short and travels, relaxed, if long; a slide in starts two or three frets below with little pressure,
picked while moving; a slide out eases off toward the nut and lifts after a few frets [P: GW-slide]. Whole shapes
slide (Knopfler's triads) [P: GW-Knopfler].

**Harmonics.** Natural: touched directly over the wire, not pressed, released right after the stroke; at the 12th
fret the index may lie across strings [P: MR-harmonics]. Artificial/harp: the fretting hand frets normally, the
picking hand's index touches 12 (5, 7, 9) frets above and another finger or the thumb plucks [P: Wikipedia CGT].
Pinch: fretted normally. Tapped harmonics: not found.

**Muting with the fretting hand.** Dead notes and chokes: pressure released, fingers not lifted [P: MR-mute]. The
underside of a fretting finger mutes the next higher string, its tip the next lower one [P: MR-tapping]. Power
chord on A and D: a finger touches the low E, the little finger's side the G; the thumb over the top can mute the
low E [P: how-to-play-electric-guitar, PG-palm].

**Barres.** The index flat, then rolled onto its thumb-side edge, close and parallel to the wire; thumb behind,
halfway down the neck or lower, opposite the index or between index and ring; wrist low, elbow close to the body;
the arm pulls back [P: StringKick]. A-shape: the ring finger across strings 4-3-2, muting the first [P: StringKick].
Partial: the index's end joint collapses across the strings it needs; only the outer strings need pressing
[P: Niedt-bars]. A roll between neighbouring strings at one fret: one finger lies on both and shifts its pressure
[P: PG-roll].

**Tapping.** Index or middle finger; with a pick in the hand the middle (the pick stays between thumb and index);
the thumb rests on the neck's top edge; the tap firm, behind the wire, held; released with a sideways flick, either
way; the tapping hand's palm mutes the bass strings [P: GW-tap, GW-tap5, MR-tapping].

**Posture, fretting hand.** Classical: thumb straight behind the neck, opposite the index or behind the second
finger, never over the board; fingertips land square; elbow out at low frets, in at high ones [P: Dummies-LH,
Wikipedia CGT]. Above the 12th fret the heel of the hand rests on the upper bout [SN: Niedt-high]. Thumb over the
top is for bends, vibrato and muting the low E; behind for barres and stretches.

**The pick.** On the side of the index's first joint under the thumb's pad; 5-10 mm showing (2-5 for tremolo);
edge turned 15-20° [P: MR-pick, GW-tremolo]. Four joint motions: elbow, forearm rotation, wrist side to side
(commonest), wrist flexion [P: GW-anatomy]. Grady's strokes: escaping upward on the upstroke or the downstroke (a
slanted path; string changes happen on the escaped stroke), double escape (an arc), trapped (parallel to the
strings: sweeps) [P: Grady]. Excursions and angles: not found.
- Anchor: the heel lightly on the bridge, or the little finger on the body; floating for strumming [P: MR-pick;
  SN: forum].
- Strumming: a constant pendulum, through rests and single notes too [P: PG-palm]; elbow with forearm rotation
  [R: LSU]; hand displacement 1-17 cm, rotation about ±80°, down faster than up, two players at 120-140 a minute
  [R: PMC7583031]. The upstroke takes the top half of the strings [SN: Raitt].
- Palm mute: the fleshy side of the hand at the bridge, just covering the strings; heavier a little toward the
  pickup; usually down strokes [P: GW-palm].
- Pinch harmonic: on a downstroke the thumb's side touches right after the pick, little pick showing; the place
  along the string chooses the harmonic [P: GW-pinch].
- Sweep: through the string, coming to rest on the next, one motion; down toward the higher strings, up coming
  back [P: PG-sweep, GW-sweep]. Rake: muted strings dragged through into the note [SN].
- Tremolo: from the wrist, as little movement as possible [P: GW-tremolo]; Grady accepts the elbow.
- Hybrid: the pick between thumb and index plays the lower strings downward, middle and ring (rarely the little
  finger) pluck upward on higher ones, hovering "like spider legs" or resting on their strings [P: GW-hybrid].

**Fingerstyle.** Classical: forearm on the guitar a third of the way from the elbow; wrist straight or slightly
arched; the thumb in front of the fingers; i, m, a resting on strings 3, 2, 1, loosely curled; the stroke into the
palm from the large knuckle [P: TICG, Niedt-RH]. Free stroke clears the next string; rest stroke comes to rest on
it; the thumb often plays rest strokes [P: Siccas]. Planting: the finger on the string before it plucks; one after
the other, or all at once going up an arpeggio [P: CGC-plant]. Scales alternate i-m; tremolo p-a-m-i [P: Wikipedia CGT].
- Travis: the thumb alternates basses, light palm damping on the bass strings only; index and middle (ring) the
  melody [P: PG-Travis, GW-Travis].
- Knopfler: thumb and first two fingers; the hand rests on the body, braced by the other two fingers; skin, not
  nail; thumb and second finger together; the thumb four to the bar; thumb on strings 4-5, index on 3, middle on 2,
  fast lines p-i-m [P: GP-Knopfler, GW-Knopfler2, MR-Knopfler, GW-Knopfler, PG-Knopfler].

**Bass.** Strict i-m rest strokes from the large knuckle, landing on the next lower string; a rake only going from
a higher to a lower string (one finger through both) [P: cursa, notreble-rake]. Thumb: on the pickup, or moving
(pickup for E, on E for A, ...), or floating on the strings below [P: cursa, notreble-thumb]. Slap: a wrist flick,
the thumb's bony side at the end of the fingerboard, bouncing off or going through; pop: the index hooked under D,
the middle under G, the wrist turning the other way [P: Dummies-slap, PG-slap, GW-slap]. Pick: near the bridge,
the heel damping [P: TalkingBass].

Sources: GW-bend guitarworld.com/lessons/how-to-bend-guitar-strings · GW-Timmons …/andy-timmons-string-bending ·
GP-hour guitarplayer.com/technique/string-bending-the-one-hour-workout · GP-master
guitarplayer.com/lessons/string-bending-masterclass-how-to-make-your-guitar-wail-and-sing-like-the-pros · MR-bends
musicradar.com/how-to/guitar-lesson-get-started-with-string-bends · MR-clean
musicradar.com/guitartechniques/how-to-play-perfect-clean-string-bends-494563 · Grimes 2014
pmc.ncbi.nlm.nih.gov/articles/PMC4108333 · GW-Knopfler guitarworld.com/lessons/dire-straits-mark-knopfler-guitar-lesson ·
PG-vibrato premierguitar.com/lessons/shake-it-off-everything-you-need-to-know-about-vibrato · MR-vibrato
musicradar.com/how-to/improve-your-vibrato-in-20-minutes · GW-vibrato
guitarworld.com/lessons/killer-vibrato-how-master-five-essential-performance-techniques · Wikipedia CGT
en.wikipedia.org/wiki/Classical_guitar_technique · Özaslan iiia.csic.es/media/publications/ttho.pdf · UFMG thesis
repositorio.ufmg.br//bitstreams/dae7dfe1-d51f-47d0-b4f0-36ca5f79b096/download · fretjam fretjam.com/pull-off.html ·
MR-tapping musicradar.com/tuition/guitars/30-day-guitar-challenge-day-29-tapping-masterclass-626706 · GW-slide
guitarworld.com/lessons/learning-slide-how-legato-technique-can-enhance-your-sound · MR-harmonics
musicradar.com/how-to/guitar-basics-getting-started-with-natural-harmonics · MR-mute
musicradar.com/how-to/how-to-improve-your-fret-hand-muting-on-guitar · PG-palm
premierguitar.com/lessons/beginner/how-to-palm-mute · StringKick stringkick.com/blog-lessons/barre-chords ·
Niedt-bars douglasniedt.com/Bars-Collapsing-1st-Finger-To-And-From-Bars-Part-2.html · PG-roll
premierguitar.com/lessons/fretboard-workshop-roll-the-bones · GW-tap
guitarworld.com/lessons/how-to-two-hand-tap-like-eddie-van-halen · GW-tap5
guitarworld.com/lessons/5-ways-to-make-two-hand-tapping-work-for-you · Dummies-LH dummies.com (how to position
your left hand for classical guitar) · MR-pick musicradar.com (do you know that there's a right and wrong way to
hold a guitar pick) · GW-tremolo guitarworld.com/lessons/getting-started-tremolo-picking · GW-anatomy
guitarworld.com/lessons/guitar-anatomy-four-fundamental-movements-every-guitarist-should-know · Grady
troygrady.com/2018/11/16/four-fundamental-pickstrokes-can-you-spot-them · LSU
repository.lsu.edu/mechanical_engineering_pubs/891 · PMC7583031 pmc.ncbi.nlm.nih.gov/articles/PMC7583031 ·
GW-palm guitarworld.com/lessons/techniques/palm-muting · GW-pinch guitarworld.com/lessons/techniques/pinch-harmonics ·
PG-sweep premierguitar.com/lessons/shred/get-started-with-sweep-picking · GW-hybrid guitarworld.com (in-depth
guide: hybrid picking) · TICG thisisclassicalguitar.com/right-hand-technique-for-classical-guitar · Niedt-RH
douglasniedt.com/techtiprighthandposition.html · Siccas siccasguitars.com/blogs/stories/rest-stroke-vs-free-stroke-classical-guitar ·
CGC-plant classicalguitarcorner.com/right-hand-preparation · PG-Travis premierguitar.com/twang-101-travis-picking-essentials ·
GP-Knopfler guitarplayer.com/players (Mark Knopfler on his picking technique) · MR-Knopfler
musicradar.com/artists/mark-knopfler-evolution-of-his-fingerpicking-style · PG-Knopfler
premierguitar.com/lessons/intermediate/mark-knopflers-fingerstyle-finesse · cursa cursa.app (right-hand plucking
mechanics; thumb anchor and floating thumb) · notreble-rake notreble.com/?p=116495 · Dummies-slap, PG-slap
premierguitar.com/on-bass-slap-bass-fundamentals, GW-slap guitarworld.com/lessons/techniques/how-to-play-slap-bass ·
TalkingBass talkingbass.net/bass-technique-pick-for-beginners. A motion-capture set of two-handed guitar playing
exists (Xu & Wang, SIGGRAPH Asia 2024, arxiv.org/abs/2409.16629); not opened.

## 5. Could not be read

Sayegh 1989 (paywalled); Radicioni, Anselma & Lombardo 2004; Tuohy & Potter; ElKoura & Singh 2003 (cost details);
Norton 2008; Burns 2007; the classical method books (Shearer, Tennant, Duncan, Iznaola); Trajano de Lima et al. 2004
(right-hand fingering, record only); Grady's paid material. No public data set of finger-marked tabs was found.

## 6. The planner (built 2026-12-01)

`src/Fretbuzz.Charts/Guitar/Hands/Fingering/`, in passes, each a file of `FingeringPlanner`:

1. **Phrases**: notes struck together are an event; what still rings under it; what is held as a shape (the
   chart's, or an arpeggio found in the notes); whether the hand was free before it (an open string, a pause).
2. **Shapes**: every way a hand can hold an event (fingers for its notes and where the index finger is), with what
   it asks: pairs of fingers stretched or crowded in millimetres on a real neck (`Music.Guitar.HandReach`: for each
   pair a distance held without effort and the most it reaches, scaled by the hand's size), what a finger costs to
   use, to bend, to lay across strings (`Music.Guitar.FingeringStyle`: `Rock`, `Classical`), a lean toward a finger
   per fret, the chord book's way for chords.
3. **Path**: the cheapest path. Every hold carries, along the cheapest way to it, where each finger last was
   (string or strings, fret, where the hand was, when), so a move is judged against more than the note before:
   fingers stay in order and within reach of where the others just were, a finger's travel is measured from its own
   last note. The hand's move costs most (less with time, with a guide finger, over an open string or a pause, both
   together both; a move shorter than 50 mm is a share of one). A shape moved along the neck keeps its fingers; a
   line isn't played by one finger slipping along a string; what a technique needs is a rule.
4. **Figures**: three events in a row that come again are a figure; a second run of the path leans on how each
   single note of a figure was most often fingered.

`tools/Fretbuzz.Takes --fingering <song> --blind --explain <from> <to> [--ways]` prints what the search weighed;
`--fingering run:0/3,0/5,1/2+2/2` plans a run of notes typed in; `--style rock|classical`, `--reach small|medium|large`.

| Measure | Before, sample | Now, sample | Before, Hurricane lead | Now |
|---|---|---|---|---|
| Fingers as the chart's | 80.84 % | 82.59 % | 98.56 % | 96.29 % |
| ... single notes (1 330) | 61.7 % | 61.4 % | | |
| ... notes struck together (37 142) | 81.8 % | 83.2 % | 98.9 % | 96.6 % |
| ... bends (106) | 84.9 % | 89.6 % | 100 % | 100 % |
| ... hammer-ons and pull-offs (306) | 49.7 % | 98.0 % | 50 % of 6 | 50 % |
| A finger per fret from the chart's hand position | 70.15 % | 73.12 % | 65.61 % | 66.80 % |
| Hand within a fret of the chart's | 94.68 % | 94.78 % | 99.03 % | 99.48 % |
| Shifts per 100 notes | 7.0 | 8.1 | 14.0 | 14.1 |
| ... with a guide finger | 68.0 % | 58.4 % | 56.9 % | 54.2 % |
| ... over an open string or a pause | 18.6 % | 21.8 % | 25.0 % | 24.7 % |
| Finger travel, mm a note | 10.6 | 11.1 | 18.5 | 19.1 |
| Hops per 100 notes | 1.12 | 1.26 | 0.67 | 0.82 |
| Repeated figures fingered alike | 82.8 % | 92.4 % | 71.4 % | 95.8 % |
| Technique violations | 7 | 5 | 0 | 0 |
| `--check` faults (sample) | 94 | 98 | | |

Read with care: the old planner's weights were tuned on this sample for weeks, the new one's for a day. Where the new
one disagrees with the charts it mostly prefers the ring finger to the little one where the ring reaches without
effort (Hurricane's lead: 19 notes at the 12th fret; 1979's riff), which is the rock convention the sources
describe, and keeps the hand where it is under a new shape where the chart moves it (Somebody Told Me). Shifts are
more, not fewer: a shape moved along the neck now moves the hand instead of being taken with other fingers in
place (Rise Above: 89 → 97 %), and that counts as shifts. The Wanted Dead or Alive intro is the guide-finger figure
(middle finger on the G string throughout, index and ring alternating on the high E) without a rule of its own.

Single notes with a chart finger are few (1 330) and 147 of them are one riff of 1979, which sits on an edge between
the ring and the little finger: it moved that figure between 61 and 73 % from one round of tuning to the next. Figures
of two, three and four events measure alike (82.5, 82.6, 82.6 %).

Tried and dropped: weighting the hardest move of the whole path (Hori 2016; no gain, and a song-long maximum means
little: it would have to be per phrase); leaning on how shapes struck together were most often fingered (the
majority of a first path was as often the wrong way: 82.1 → 81.4 %).

## 7. The intents (built 2026-12-01)

The plan's last pass, `HandIntent` (`Fingering.Intent`), says what the hand does with the fingering; `HandMotion`
carries it out and decides nothing about fingers any more (its passes that did moved here unchanged: holds, barres
that grow, harmonics under one lying finger, letting go behind other fingers and when done, the hand shifting as
one). New with it:

| Intent | Rule | Source |
|---|---|---|
| Guide finger | The finger that played last before a shift and plays first after it, on the same string, stays on the string, lets up and glides there with the hand (`FingerHold.Guide`, `GlideFrom`/`GlideTo`). | Niedt |
| Planted for a pull-off | The finger a pull-off goes to is down with the note it comes from, as early as it is free. | Bontempi 2024 |
| Supporters | The fingers behind a bending finger (was `HandMotion.AddHelpers`; `FingerHold.Supports`). | teaching |
| Landing order | Fingers of a chord land 20 ms apart from the lowest string, over 60 ms at most (`FingerHold.Early`). | [EST] |
| Grip | `Grip.Over` for bends, vibrato and thumb-fretted notes (rock only: `FingeringStyle.ThumbOver`), `Barre` for an index finger across three strings or more, `High` from the 15th fret; spans of one grip within 1.5 s are one. The motion eases them in 0.3 s, there 0.1 s ahead (`HandPose.Over`/`Barre`/`High`). | section 3; times [EST] |

A first version let every finger whose next note was on its string guide: fingers that had played half a second
earlier were dragged along twelve frets by another finger's slide (Hurricane: 10 passages out of shape).
`Takes --fingering <song> --motion` counts the intents. Hurricane's lead: 932 holds, 56 guides in 195 shifts, 30
supporters, 296 fingers landing ahead; thumb over for 22 s, past the heel for 22 s. `Shots --song --check` on it:
0 passages out of shape, 1225 jerks, 142 joint snaps (Hands 4: 0, 1231, 164; with the new planner alone 0, 1218, 123:
the landing order costs some snaps). The view draws nothing of the grips yet (step 5).

## 8. The view (built 2026-12-01, stills and numbers only)

- The thumb takes the plan's grip (`HandPose.Over`, `Barre`, `High`) instead of reacting to a pulled string with a
  lag of its own: over the top ahead of a bend or vibrato, low for a barre, kept at the heel from the 15th fret.
- A bend's push comes from the wrist: the palm's home past the neck's edge moves with the pushed string
  (`FrettingFit.PastHome`). Weakly: held firmly, a vibrato shook the whole hand (Hurricane's lead: 1235 → 1386 jerks).
- A fingertip alone in its fret comes down where that finger does (`FretHand.BehindWire`: index 13 mm behind the
  wire, then 10, 8, 6; Heijink and Meulenbroek measured 4 to 16 mm and the order, the split is [EST]).
- Not done: the index rolled onto its side in a barre; a classical vibrato along the string.

Hurricane's lead after it: 0 passages out of shape, 1241 jerks, 150 joint snaps.

## 9. The picking hand (built 2026-12-01, stills and numbers only; nothing heard)

`Charts/Guitar/Hands/Plucking/` replaces `Picking.cs`. One model for a pick and for fingers: an `Attack` says which
strings sound, with what (`PluckWith`: pick, thumb, index, middle, ring, little, slap, pop), which way and how spread.

| Pass | File | What it decides |
|---|---|---|
| Mode | `Plucking.Mode.cs` | Pick, fingers or hybrid per stretch (stretches split at gaps of 1.5 s). The chart's plucking fingers win; else what is chosen for the song's part: a pick (the default for every part, a bass's and a nylon guitar's too) or the fingers (`PluckChoice`). Nothing is guessed from the instrument or the notes. With a pick, strings struck together that it can't strum (more than one silent string between) make the stretch hybrid. |
| Strokes | `Plucking.Strokes.cs` | The pendulum on the run's grid, kept through rests and legato notes; single notes and power chords (up to three strings) all down when slow or palm-muted eighths; strums of four strings or more follow the beat's pendulum (down on the beat, up between, from the quickest step within 1.3 s), an up strum at 0.75 of the force, an accent at 1.35 [EST]; one note per string on neighbouring strings is swept on in the direction of travel; the chart's strokes win. Strums carry their strings and spread (`Songs.Guitar.Strumming`, which the synth uses too). |
| Fingers | `Plucking.Fingers.cs` | A path search over the attacks like the fretting hand's: home strings, no finger twice quickly, crossings uncrossed, the thumb on the bass voice; weight sets `PluckStyle.Classical` (nylon), `ThumbAndTwo` (steel and electric: Travis, Knopfler; ring and little finger braced on the top) and `Bass` (i-m, rest strokes, rakes). |
| Motion | `Plucking.Motion.cs` | `PluckPose` per frame: the pick's row and swing, or each finger's string, plant and pull; how much of a pick hand it is (eased over 0.4 s around a change of mode). |
| Bar | `Plucking.Bar.cs` | Per stretch of the tremolo bar's uses: reached for when nothing is played while it moves and there is time to get there and back between strokes (`HandTiming.Move`), else held by some fingers while the hand plays (`docs/whammy.md`). |

The view draws a second posture for the hand (`HighwayView.DrawPluckingHand`: palm over the strings, fingers hanging
onto their strings, the thumb ahead of the index toward the neck) and eases between it and the pick posture; the
pick is drawn only while it is held. Look → "Pick strokes and plucking fingers" (off by default; on in the
fingerstyle lessons) marks them on white discs at the hand: p, i, m, a, and an arrow for a pick's stroke.

Data: `GuitarNote.Pluck`, `GuitarPart.Kind` (nylon, steel, electric), imported from Guitar Pro (right-hand fingers,
the track's program). Lessons P11 mark their plucking fingers (`GuitarChartBuilder.Plucked`) and have their ghost
hands back. The demo has a "Fingerstyle" scene.

Measured (`tools/Fretbuzz.Takes --fingering <song> --plucking [--list]`, `--sample <list> --plucking`) over the
sample: every guitar part is played with a pick (one two-second hybrid stretch in Wake Me Up When September Ends),
every bass part with the fingers; 83 quick strokes repeated in one direction among some 25,000 (pendulum strokes
either side of a hammered note, and the charts' own up strokes). Dust in the Wind (not in the sample): the lead is
guessed as fingers throughout, the thumb on 588 of 1201 attacks (Travis picking); the strummed rhythm part as a pick.
(These figures are from the guessing rules, which are gone: now every part is picked, bass parts too, until the
fingers are chosen for it; `--plucking --fingers` lists a part as chosen.)

### Second round (2026-12-01, after the user's review: "a complete makeover of anything skipped")

The first round moved the techniques of Hands 4 over instead of rebuilding them, and said otherwise. What the
second round rebuilt from section 4b, and what is still as Hands 4 had it:

| Technique | Now decided by the plan | State |
|---|---|---|
| Bends | Which way a string goes (`HandIntent.Bends.cs`, `FretHand.BendToward`: the top strings are pushed toward the low strings, the low ones pulled; strings bent or shaken together go one way, under one finger or several; away from a string held still beside it); helpers for double-stop bends, long vibrato, slides into bends, at the first fret, past a busy finger. The view turns the forearm about the neck's edge at the index's knuckle (`BendLever` 55 mm, at most 0.45 rad [EST]) instead of sliding the palm. | Rebuilt. Since string forces (2026-12-01, [string-forces.md](string-forces.md)) helpers, the thumb's hook and the bending finger follow the force in newtons; per-finger limits are `HandStrength`'s. |
| Pre-bends | One clock (`HandIntent.PreBendDown`/`PreBendAfter`); the view's string follows it. | Rebuilt. |
| Vibrato | Backed by helpers when 0.3 s or longer; grip over the top when wide. | Partly: the classical vibrato along the string is not drawn; rate and depth are Hands 4's. |
| Grips | A barre grip for three strings or more under any finger (a ring-finger barre too); the thumb stays hooked past the heel. The thumb behind the neck is opposite the first two fingers (was 22 mm to the nut's side of the index). | Rebuilt. No index roll or wrist drop is drawn for a barre, no hinge barre. |
| Legato | Every finger of a pull-off run is planted from the run's first note, and under a tap. | Rebuilt for pull-offs. Trills and left-hand taps are plain presses; the flick is Hands 4's. |
| Staccato | The fretting finger lets the string up after `GuitarNote.StaccatoHold` (the synth's clock) and stays on it (`FingerHold.Stopped`). | New. |
| Slides | A finger lets the string up along an unpitched slide (`FingerHold.Fades`). Planning the hand as unmoved by one was measured and dropped (82.59 to 82.52 % agreement). | Partly. |
| Capo | Frets at or under the capo are open to the planner. | New. |
| Thumb fretting | A note the chart gives the thumb takes the over-the-top grip. | As before: the thumb's tip is not put on the note; the planner never chooses the thumb itself. |
| Harmonics, dead notes, chokes | | As Hands 4. Artificial and tapped harmonics are not told apart on import. |
| Strums | See Strokes above; force in `Attack.Force`, `PluckPose.Force` scales the hand's roll. | Rebuilt. Rocksmith's strum directions and Guitar Pro's brushes are still not imported; the synth strums by the chart's marks, not the plan's strokes. |
| Hybrid picking | `PluckPose.Hybrid`: middle and ring finger hover and pluck beside the pick, with marks. | New (it was planned and never drawn). |
| Fingerstyle | The ring finger braces only where the stretch never plucks with it (`RingBraced`); the fingers' set moves across the strings with what they play (`SetAt`); the classical school plucks the classical way. | Rebuilt. No fingerstyle tremolo, rest strokes are per style, not per melody note. |
| Bass | The thumb anchors a string below the one played and moves with the hand ("floating thumb"). Slap and pop are struck and hooked (`PluckFinger.Strike`), not plucked across. | New. No still of a slap exists: no chart at hand has one. |
| Palm mute | For any attack, pick or fingers (`Plucking.Played`): on 0.15 s before, kept 1 s between muted notes [EST]. | Rebuilt in the plan. The view still brings the hand into the picture for it (the bridge is outside the picture). |
| Pinch harmonic | `Attack.Pinch`: the grip moves to the pick's point. | New. |
| Tapping | `PluckPose.TapFinger`: the middle finger while the hand holds a pick, which stays between thumb and index; the index without one. | Rebuilt. |
| The picking hand's posture | | **Still a constructed posture per mode**, not a fit with contacts; where along the string the hand plays is the picture's edge; pick slant, tremolo motion and the pick scrape are Hands 4's. |

Hurricane's lead after the round (`Shots --song --check`): 0 passages out of shape, 1258 frames where the hand jerks,
158 where a joint snaps (before the round: 0 / 1241 / 150). The sample's agreement is unchanged (82.59 %). All of
it is stills and numbers: nothing was seen in play or heard.

Not built from the plan, and open:
- No Dire Straits song is in the library: the electric thumb-and-two way is untested on the music it was made for.
- The picking hand's place and posture (the table's last row).
- Guitar Pro brush durations, rasgueado and Rocksmith's strum directions are not imported; the synth doesn't hear
  the planned strokes.
- Stroke marks are on the highway only, not in the tab.
- Every amplitude and time of the motion is an estimate by eye.

## 10. Settings and the classical style

Look (Profiles → Highway look): "Hand size" (small, medium, large; the classic fret rule is gone) and "Fingering
style", both in `Profile.Guitar`, handed to the chart as `PlayedBy`.

A pick or the fingers is chosen per part of a song (user's decision, 2026-12-01: a pick for everything by default,
no guessing): Songs → "Played with" under the part's row, kept in `machine.json` (`MachineSettings.Fingerstyle`,
the parts played with the fingers by `SongTones.Key`) and handed to the chart in `PlayedBy.GuitarPlucking`
(`InstrumentSupport.PlayedBy`). Lessons and the Look screen's demo have no such choice: they are picked except
where their charts mark plucking fingers (P11, the demo's fingerstyle passage).

The sample planned blind in both styles:

| | Rock | Classical |
|---|---|---|
| Fingers as charted | 82.59 % | 81.97 % |
| Single notes | 61.4 % | 81.4 % |
| Chord notes | 83.2 % | 81.9 % |
| Bends | 89.6 % | 77.4 % |
| Legato | 98.0 % | 100 % |
| A finger per fret | 73.1 % | 69.0 % |
| Shifts per 100 notes | 8.1 | 7.8 |
| Figures alike | 92.4 % | 89.5 % |

The charts are rock charts, so bends and chords agree better with the rock weights; the classical weights use the
little finger where rock avoids it, which one riff of 1979 (147 of the 1330 charted single notes) happens to chart.
No classical chart with fingers was at hand to measure the classical weights against their own school.

## 11. Order of work and where it stands

See ADR 0021 for the decisions. Order of work, on the branch `fingering-2` (on top of `hands-4`):

1. **Done**: the baseline above, `FingeringReport`, the sample list.
2. **Done**: this document and ADR 0021.
3. **Done** (section 6): reach in millimetres and `FingeringStyle`; the planner's passes; the old planner deleted;
   measured against section 1.
4. **Done** (section 7): the plan's intents (guides, planted fingers, supporters, landing order, grips); the motion
   carries them out.
5. **Done** (section 8): the view: grips, bends from the wrist, fingertips' places in the fret.
6. **Done** (section 9, with what is open): the picking hand: attacks for pick and fingers, the mode per stretch,
   its motion, a posture for playing with the fingers.
7. **Done** (section 10): the settings, the classical weights measured, the status.
8. **Done** (section 12): the third round, trivial mistakes and the hand through a shift.
9. **Done** (section 13): the fourth round: the hand's frame first, the palm by the song's time, a finger across
   two strings on its pad.

Where it stands (2026-12-01): merged into `main` at the user's request. The user played Hurricane after the last round
("much better") and compared Wanted Dead or Alive in both formats. Decided by the user: where a chart gives fingers
and hand shapes they win over the plan's own (the Rocksmith file's D section holds the chart's shape for its whole
8 seconds and reaches for the riff with the ring finger; the Guitar Pro file, with nothing given, lets the shape go
and reads better); making that a setting is for later (PLAN, section 9b). Not seen in play by anyone: the picking
hand's second round, fingerstyle, the classical style. Nothing was heard (the synth strums with the shared
`Strumming`).

## 12. Trivial mistakes (third round, 2026-12-01; listings, numbers and a few stills, nothing seen in play)

The user, playing Hurricane: its intro (one note under the index, then the charted 1-4 shape on it) took the middle
finger, "a trivial mistake", and asked for a look through more songs and for fewer jerks and snaps.

### A lint

`FingeringLint` (Charts) lists what a guitarist sees as plainly odd, whatever a chart says: `tools/Fretbuzz.Takes
--fingering <song> --lint [--list]`, or `--sample tools/fingering-sample.txt --lint`.

| Kind | What it is |
|---|---|
| swap | a note struck again within a passage under another finger |
| wobble | the hand going a fret away and straight back |
| slip | one finger for two frets of a string in a row, with no slide |
| tucked | a finger under the fret the hand gives it, with the right one free |
| stretched | a finger past the fret the hand gives it, with the right one free (not the rock hand's ring and little finger one fret on, not a bass's one-two-four) |
| crossed | a higher finger on a lower fret |
| hop | one finger for two strings at different frets in a hurry |

It is a list to read and to count, not a score: some of what it finds a player does on purpose (a swap to free a
finger for what comes).

### What was wrong, and what the rules say now

| Seen | Cause | Now |
|---|---|---|
| Hurricane's intro under the middle finger | the figures pass took a run of one note for a figure and leaned on the finger the same note has in a later lick | a note struck over and over is no figure |
| fingers under their fret, the middle finger a whole step from the index with the ring free | single notes had one flat cost for not being a finger per fret | the hand's frame: per fret a finger is under its own (`Tucked`), the middle finger reaching (`MiddleReach`), ring and little finger reaching cost little (`Lean`); shapes held together are judged as shapes |
| a fret played by two fingers on two strings in turn | nothing said a fret is one finger's | `SameFret` while the hand stays (not while the first note rings, nor around bends) |
| the ring finger kept off a fret after a bend or a little finger's note half a second earlier | the bend-hop rule and the ring-little stretch had no limit in time | both hold from one note to the next only |
| a hop counted through other fingers' notes | the same | a hop is between consecutive notes |
| a chord's inner shape moving the hand | a shape written inside a longer held shape was placed anew | it keeps the outer shape's place |
| a "guide finger" that landed elsewhere in the hand | a shift counted as guided whenever a finger stayed on its string | guided only when the hand goes as far as the finger does |
| a note back under another finger after its neighbour | nothing | a note comes back to the finger that had it (`Restruck`) |

### The sample (blind, rock)

| | before the round | after |
|---|---|---|
| fingers agreeing with the chart's | 82.59 % | 83.30 % |
| single notes / chords / bends / legato | 61.4 / 83.2 / 89.6 / 98.0 % | 58.6 / 84.0 / 94.3 / 100 % |
| a finger per fret where the chart marks none | 73.12 % | 76.61 % |
| lint: swap / wobble / slip / tucked / stretched / hop (79,578 notes) | 871 / 166 / 59 / 1099 / 408 / 11 | 228 / 152 / 58 / 161 / 14 / 6 |

(The first lint figures include false alarms the lint itself has since lost: chart-given pairs, the rock reach.)
The charted single notes agree less than before (61.4 to 58.6 %): 39 notes of 1330, most of them one riff charted
with the little finger where the frame gives the ring finger. Classical weights: 83.26 % (single 73.2, bends 75.5).
Hurricane's lead: 96.65 % (bends and legato 100 %); its lint is down to two charted barres, two wobbles, one tucked
finger and one stretched one.

Still there: 228 swaps (the commonest: index after middle or ring on the same note a moment later, many on bass
parts where the hand shifts by a fret between them), 152 wobbles, 58 slips. No recordings or lessons of the songs
were consulted; what counts as odd is the lint's rules.

### The hand through a shift

`tools/Fretbuzz.Shots --song <file> --check` also counts where the hand starts or stops at a stroke (its velocity
changing by more than 0.25 units from one frame to the next); `tools/Fretbuzz.Takes --fingering <song> <part>
--motion --trace --from a --to b` lists the pose a sixtieth of a second at a time.

| Seen | Cause | Now |
|---|---|---|
| the palm fetched in one frame at the end of a quick chord shift | the palm followed where the fingers wanted it through a lag, fell a fret and more behind, and was pulled in when the first finger pressed | the palm travels with its fingers; the lag works on its place about them |
| the index over the 19th fret with the ring finger still sliding to the 15th | a finger went to its next note's fret as soon as it was free, wherever the hand was | a finger that doesn't press stays over the frets the hand has under it, and on its side of the fingers that press (`HandMotion.At`, one pass) |
| the hand's position on its way while a chord was still held | a shift was timed from the position before, not from when the hand was free | `HandShift.Free` (the plan's): after the last notes fretted there, held shapes and sustains included, as far as the shift keeps its time |

Hurricane's lead, 13,613 frames:

| | before | after |
|---|---|---|
| passages with a finger out of shape | 0 | 0 |
| frames where a joint snaps | 160 | 116 |
| the hand turning more than 5 degrees in a frame | 19 | 2 |
| the hand moving more than 1.2 units in a frame | 14 | 9 |
| more than 0.5 units in a frame | 140 | 226 |
| frames over the jerk threshold (0.12 units or 2.5 degrees) | 1271 | 1399 |
| free fingers, units a second / turns a second | 1.59 / 3.67 | 1.25 / 3.60 |

The last three rows are not an improvement in number: a quick shift is now travelled over four or five frames
instead of half-travelled and then leapt, and each of those frames is over the threshold. What is left at the top of
the list is the chart's own: slides of five frets in 80 ms, ten frets between two notes 120 ms apart.

### A fingertip in the wrong fret (2026-12-01, the user in play: "this shows incorrect play")

Hurricane's intro: the ring finger bends the B string at the 10th fret, the little finger plays the high E there,
and the little finger was drawn in the 11th fret. Three fingertips were asked into one fret (the bend, a helper
behind it, the little finger) and the view kept them a fingertip apart, over the wire. At the solo's 22nd-fret
bends it was two thirds of a fret out.

| Cause | Now |
|---|---|
| the view moved fingers sharing a fret apart without an end | a fingertip never leaves its fret: the last one stops short of its wire and the ones before it move back, lying closer than fingertips are broad where the fret hasn't the room |
| helpers counted only the bending finger in its fret | fingers that play other strings at that fret meanwhile take their room: the helpers stand a fret behind |
| a helper behind another helper was let go as "two fingers on one note" | a bend and the fingers behind it are placed together |
| a one-fret change of the hand's position let a helper go while its bend was held | a finger that holds its note through a shift keeps the hand |

`Shots --song <file> --check` counts frames with a pressing fingertip drawn outside its fret's wires
(`HighwayView.HandOffFret`): Hurricane's lead 305 before, 0 after; 0 on the leads of Voodoo Child, Tuesday's Gone,
Wake Me Up When September Ends and Sir Duke. This is the check that a still shows the note the chart says.

## 13. Re-assessment: the hand's frame first, the palm by the song's time (fourth round, 2026-12-01; listings, numbers and a few stills, nothing seen in play)

From the user's play: at the end of Hurricane the ring finger bent the G string at the 14th fret, hopped to the
B string's 15th and back, the little finger idle and a helper parked beside it; two strings bent together were
one flat finger, where a cover shows two fingers. Asked to re-assess why such things remain, the answer was the
design, not a missing rule:

| Cause | Now |
|---|---|
| The planner weighed every finger for every note against the notes before it. A quarter of the sample's single notes left the hand position the chart itself gives. | A single note's ways are places for the hand: with the index at a fret, the note's fret says the finger (`HandReach.FrameFinger`: a finger per fret where a real hand reaches it, one-two-four where the frets are longer than the hand, a bass near the nut). Inside the chart's position where the note lies in it. The exceptions have names (`FingeringPlanner.Shapes.cs`, `InTheFrame`): a chord's finger tucked under its fret, the ring finger on the little finger's fret (bends and shaken notes; where it reaches without a stretch, by the style: `FingeringStyle.RingReach`), the index back a fret, the little finger a fret past. While the hand stays, fingers keep their frets (`TwoFrets`). |
| The chart's one finger for two strings bent together was followed. | They take a finger each, side by side: the index and the middle finger where there is time to bring the hand (the end of Hurricane's solo, as the user saw it played), the middle and the ring finger where the index is busy in the lick (`BendTogether`, [EST] from that report). The chart's hand position, which is its one finger's, doesn't bind them. |
| The index walked between two strings at its fret. | Going back and forth it lies across both (`HandIntent.LieAcross`): the small barre of a pentatonic box. **Removed 2026-12-02** (section 16, last paragraph): it walks again. |
| The palm followed its fingers through filters that remembered the last frame (a lag, a carried turn, a warm start): a still was not the hand of the song played, and each rule that fixed a jerk moved it. | The palm's place is worked out by itself at moments 25 ms apart and is their average over 150 ms before and after now (`HighwayView.PalmAround`, `PalmSample`): a function of the song's time alone. It sets off before the fingers must be somewhere. It is still never further from where the fingers want it now than pressing fingers reach. The string free fingers hover at is the same average. What still remembers frames: free fingers' 80 ms drift and the picking hand's forearm. |
| A finger pressed in the new position 35 ms ahead of its note while the hand was given until the note to get there. | In a shift with less time than the hand takes, the first fingers there land with their note (`HandIntent.LandWithAHurriedShift`). |

Reference licks are tests now: Hurricane's outro box (3, 1, 4, 1 without a shift:
`Fingers_keep_their_frets_in_the_hands_frame`) and two strings bent together
(`Two_strings_bent_together_have_a_finger_each`).

Figures (Hurricane's lead unless said):

| | before | after |
|---|---|---|
| a finger per fret from the chart's position (lead / second lead) | 79.5 / 78.7 % | 81.2 / 81.6 % |
| the same, bass | 54.5 % | 44.9 % (one-two-four is not a finger per fret: by design) |
| the same over the sample | 76.6 % | 71.3 % (the bass parts) |
| agreement with the chart's fingers | 96.65 % | 95.81 % (bends 53 %: the chart's one finger for two strings is not taken) |
| sample agreement, rock / classical | 83.30 / 83.26 % | 83.17 / 83.26 % |
| lint over the sample: swaps, wobbles, slips, tucked, stretched, hops | 228, 152, 58, 161, 14, 6 | 255, 122, 56, 194, 2, 6 |
| `Shots --check`: out of shape / outside its fret | 0 / 0 | 0 / 0 |
| frames where the hand jerks (faster than 7 units a second) | 1399 | 1375 |
| starts or stops at a stroke | 158 | 131 |
| joints that snap | 116 | 174 (the palm's place is now measured as drawn, under its fingers; fingers alone: about as before) |
| a frame at 320 x 180 | not measured | 1.1 ms |

The jerk count hardly moved, and it won't by smoothing: it counts speed, and the fast frames are shifts the chart
asks for (four frets in the 120 ms between two picked notes going into the outro lick). Voodoo Child's lead has
2 passages out of shape with the new palm (0 off-fret); not looked into.

Open: free fingers and helpers are not yet decided with the frame (a helper can still wait beside a finger that
plays); the palm's solve started cold has two answers in places (turned or not) and the average blends through
them; the lint's swaps rose with the ring finger's free reach; a player's two-finger bend pair is one report.

### A finger across two strings (same day, from the user's screenshots of the running game)

The user's screenshots showed what the stills checked before had not been looked at for: a finger laid across two
strings (the index over the B and high E string in a box, over G and B for the pull-offs between the two-string
bends) reached two and three strings past them and held them with its middle bone. The palm's fit let any lying
finger pass its last string by up to 1.3 of its last bone (Hands 4, third round, to keep the knuckle from being
asked back) and asked a small barre for a straight finger. Neither is how it is done: across two or three strings
the tip is on the last of them and the pad of the last bone holds the others, the end joint giving, the hand where
it is. Now only a finger whose middle bone lies on the strings too (many strings: a full barre) passes them and
asks the knuckle back (`mayPass` and the lying residual of `FrettingFit` count by `WholeFinger`).

In the same lick the ring finger went from the B string over the middle finger on the G string to the D string
and back. A finger doesn't go over the one beside it in a fret (`Crossed`, in the path); the finger already there
may take the next string, reaching up from its place in the frame (`ReachUp`). The lick is a test
(`A_finger_does_not_cross_over_the_one_beside_it_in_a_fret`).

Hurricane's lead after it: 0 out of shape, 0 outside its fret, 1367 jerks, 128 starts or stops, 135 joints that
snap. Open: in a plainer passage than the song's the plan still prefers the middle and the little finger for the
pair over reaching up; whether a quick two-string bend is one finger after all (the sources' "most often") is the
user's to say.

Final figures on the branch (2026-12-01): the sample 83.17 % agreement with the charts' fingers (71.2 % a finger
per fret from the chart's position, the bass parts one-two-four), lint 256 swaps, 122 wobbles, 56 slips, 185
tucked, 15 stretched, 0 crossed, 6 hops in 79,578 notes; Hurricane's lead 0 out of shape, 0 outside its fret,
1367 jerks, 128 starts or stops, 135 joints that snap; Voodoo Child's and Wake Me Up When September Ends' leads
2 passages slightly out of shape each (not looked into).

## 14. String forces (2026-12-01; stills, listings and numbers only)

The strings' forces now decide the bending finger, its helpers, the thumb's grip and brace, and how hard the picking
hand's strokes are: [string-forces.md](string-forces.md), [ADR 0022](adr/0022-string-forces.md). The "about 10 mm a
half step" of section 4b was a first guess (14 mm on a .010 at the twelfth fret). After a change to the planner or
the hands also run `tools/Fretbuzz.Takes --fingering <song> --load --sum`.

## 15. From fingerstyle play: Money for Nothing (2026-12-01; stills and numbers only)

The user played Dire Straits' Money for Nothing with the fingers and reported two things.

- **Two strings shaken against each other.** The opening double stop (A and D string, fret 5, fingers 2 and 3, both
  with vibrato) had the A string pulled and the D string pushed. The chart says only "vibrato"; the direction is the
  plan's (`HandIntent.Bends.cs`), which took each finger's string by the board's rule alone and joined only strings
  under one finger. Now every string bent or shaken together goes one way, the way of the highest of them, whatever
  fingers hold them (section 4b: "both strings travel together and stay parallel"), and not off the board past the
  lowest string. Test: `Strings_shaken_together_go_one_way`.
- **Plucking fingertips in front of their strings.** A fingertip's middle was put on its string's line and a
  fingertip's radius off the strings' plane, so from the camera it sat over the string above. One rule now
  (`HighwayView.PluckTip`, the fingerstyle hand and hybrid picking's fingers): the tip is beside its string on the side
  it plucks from (a finger under it, the thumb over it), reaches in among the strings (`PluckReach`, [EST: by eye]),
  goes through the string and on, and with a rest stroke stops against the next string.

`tools/Fretbuzz.Shots --song <file> --fingers` shoots a song played with the fingers. `--check` counts nothing of the
picking hand yet (unchanged: Money for Nothing 0 out of shape / 1383 jerks / 249 snaps, Hurricane as before).

**The picking hand among the strings** (asked for by the user after the first stills). A hand's body is drawn over the
whole picture, so a string never hid a fingertip. Now the picking hand leaves its own surface in the depth buffer
(`BodyBatch.Draw(leaveDepth:)`: nearest everywhere else) and the strings are drawn once more with a depth test
(`HighwayView._stringsOver`): a string shows over the hand wherever it is in front of it. Facing away, the hand is
behind the strings from the camera, so they cross it solid and only a fingertip that reaches in covers its string;
facing toward, the hand covers the strings and a string covers the tip behind it. With a pick the same holds (the
pick itself was among the strings before). The fretting hand is drawn as before, over everything. The strings' ring
blur is not drawn over the hand.
Money for Nothing's lead has one frame with a pressing fingertip outside its fret (491 s), from before this change.

## 16. Unhurried hands (2026-12-02; numbers, tests and a few stills; not seen in play)

From the user's play: both hands moved at the last moment and at full speed even with plenty of time (the fretting
hand's shifts and finger changes, the plucking fingers), and a plucking finger didn't look as if it reached in behind
its string. Both were mechanisms, not tuning.

**One rule for a move's time** (`HandTiming.Move(free, due, quickest)`; before, about ten separate formulas, none of
which let a move grow with the time it had). Something that may leave at `free` and has to be there at `due`:

- takes three quarters of the time it has, at least its quickest and at most a calm move's length (2.2 times the
  quickest, between 0.12 and 0.6 s; [EST]);
- leaves as late as that allows and is there up to 100 ms before it is due (no dash at the last moment, no dash
  and wait); with less than its quickest it takes what there is.
- `MoveAtOnce` is the same length started at once, for what goes to where it waits (a plucking finger to its string).

Who uses it:

| Move | free | due |
|---|---|---|
| a fretting finger to its next note (`HandMotion.Finger`) | its note done: the written length, or 35 % of the time to its next note (`Rings`), never before a touch | the note less its lead |
| the hand's shift (`HandTiming.ShiftOver`) | `HandShift.Free`: the notes fretted there done; a note still ringing is let go 1.25 quickest shifts before (`ShiftRoom`) | the first note there less a strike |
| the fingers of a shifting hand | the shift's start (`FingerHold.Leave`) | the shift's end (`FingerHold.Land`); a change of string is the finger's own move, made before |
| a plucking finger to its next string (at once) | through its last string | planted |
| a plucking finger down onto its string | the same | planted: 120 ms before the note with time, 40 % of the gap without |
| the plucking hand's set of fingers (at once) | its fingers through their last strings | planted |

`ShiftSpan`, `ShiftLead`, `ShiftSettle`, `FingerMove`, `HomeFollows` and the copy of the gap formula in
`LandWithAHurriedShift` are gone. Found on the way: the calm path of `HandMotion.Finger` could never run (and hid a
jump in a barre's lift); a lifted finger's curl back toward the hand's edge was part of the place the palm was laid
for, and with a finger hovering longer the fit flipped (it is taken back by `HandSolver.Lift` now); each free finger
keeps to the frets it has under it in the hand (the index waited where the little finger plays).

**The plucking finger's stroke** (`Plucking.Plucked`): through the string at the note, the tip staying in among the
strings until it is past its string (the first half of the way through); back, and with that over to its next string,
where it waits low over the strings; down onto the string calmly; pressing on it for `Plucking.Loads` (40 ms: the
string's push in `HighwayView.StringPlucks` runs on the same constant). Fingers with nothing to play ride with the
hand's set. In the view (`HighwayView.PluckTip`) a planted tip's middle is 0.3 of its radius past the strings' plane
and half a radius beside its string (before: a whole radius beside and on the hand's side, so it never overlapped
its string and arced over it), it goes with the string while the string is pushed, and its last joints curl toward
the palm as it pulls.

**Measured** (`tools/Fretbuzz.Takes --fingering <song> --motion [--list]`: moves with 0.3 s or more to make them
that arrive within 60 ms of their note; `tools/Fretbuzz.Shots --song <file> [--fingers] --check`):

| | before | after |
|---|---|---|
| Hurricane lead: finger moves at the note | 42 of 271 | 12 of 165 |
| Hurricane lead: shifts at the note | 17 of 21 | 0 of 21 |
| Wanted Dead or Alive (GP): fingers / shifts at the note | 13 / 31 | 3 / 0 |
| Money for Nothing: fingers / shifts at the note | 52 / 52 | 40 / 0 |
| Dust in the Wind: fingers / shifts at the note | 3 / 6 | 3 / 0 |
| plucking finger comes onto its string over (median) | 28 ms | 120 ms |
| plucking finger crosses to a string over (median) | 92 ms, at most 0.21 s before the note | 116 to 132 ms, right after its last note |
| Hurricane `Shots --check`: out of shape / off-fret | 0 / 0 | 0 / 0 |
| jerks / starts or stops at a stroke / joint snaps | 974 / 70 / 159 | 1013 / 84 / 133 |
| bracing thumb misses | 268 | 240 |
| sample agreement (fingers per fret) | 70.95 % | 71.00 % |

The counts that rose are at the two double slides (32.5 and 37.5 s: ten frets in 0.12 s), where free fingers now
stay behind the sliding finger instead of ahead of it. The counter's "hurried" figure (a move made in under half its
time) is left out of the table: it flags one-fret moves made over 180 ms. Dust in the Wind with the fingers: 3
frames in 11817 where a plucking tip moves more than 0.3 units, none with a planted tip off its string.

**Not done:** the free fingers' 80 ms lag is as it was (the plan had it fade on arrival; a finger now arrives before
it presses, and the snaps fell without it). Planting several fingers at once for an arpeggio, the plucking hand's
place as a fit, the pick's timing, grips, braces and tap visits keep their own times. A finger's brush is still
timed from the attack while the strings are struck around it (`StruckAt`). All constants are [EST].

**A fret taken over by another finger** (the same day, from the one frame Money for Nothing's lead had with a pressing
fingertip outside its fret, 491.85 s): the little finger hammered the 7th fret, and the next chord took the same fret
on the same string with the index, which lands early in its chord; both pressed one place for 50 ms and the little
finger was drawn pushed into the next fret. A hold is now cut when another finger takes over its fret on its string,
a strike and the landing spread before that note (`HandIntent.Holds`, beside the cut for a lower note). Money for
Nothing: 0 frames off the fret (was 1), 0 crossings (was 1); its jerks 1457 → 1475 and starts or stops 81 → 93
(where the chart itself swaps two fingers on one fret, 147.7 s). Hurricane and the sample's agreement are unchanged.

**`LieAcross` removed** (2026-12-02, at the user's request, after looking into it). The user's screenshot of
Hurricane's solo (42 s) showed the index as a bar over the high E and the B string at the 12th fret while the ring
finger bends the B string at the 15th, and they had seen "quite a lot" of one finger on two strings lately. Not from
this branch: the rule of section 13 that lays the index across two neighbouring strings when it goes back and forth
between them. It joined any run of the index's notes at one fret within half a second of each other, so one note on
the next string at its end laid the finger across both for the whole run:

- Hurricane's intro riff (21.9 to 28.7 s, the 9th fret of the G string alone, 27 notes) was drawn with the index
  across D and G because of one D-string note at 29.3 s;
- the solo's two-second hold on the high E was laid on the B string that is bent under it.

Of the index's two-string holds, 79 of 83 in Hurricane's lead and 61 of 76 in Money for Nothing's came from this
rule; Wanted Dead or Alive (GP) had none. What is left are the chart's own shapes and notes struck together. Without
the rule the index walks between the strings again where it did before section 13 (Hurricane: 20 more finger moves,
`Shots --check` 0 / 0 / 1032 jerks / 92 starts or stops / 142 snaps; the sample's agreement and lint are unchanged,
the rule was the motion's only). A narrower rule (two strings actually alternating, nothing else on them) wasn't
tried. Test `The_index_does_not_lie_on_a_string_another_finger_bends`; `tools/Fretbuzz.Takes --fingering <song>
--holds --from --to` lists what the plan asks of each finger.

**A plucking fingertip is seen to hold its string** (2026-12-03, the user: the fingers look as if they were in front
of the strings, almost touching, unlike the pick, which is seen to hit them). A matter of drawing, not of where the
tip is: in the default facing the whole picking hand is beyond the strings, every string is drawn across it in full
colour, and the hand is a third opaque, so a string that runs *behind* the hooked fingertip showed through it almost
unchanged. The pick is opaque. Now the last bone of a finger (and of the thumb) that is on its string or pulling
through it is drawn solid (`HandPlacement.Grips` → `HandLook.Grips`, `GripOpacity`; not braced fingers, not slaps):
the string disappears behind the tip, or in the other facing is drawn across it.

How much of the tip comes through between the strings (second round, same day: reaching half a radius past the
strings' plane looked like a grip but the solid tip stood so far out that it covered the strings beside its own):
only the tip's end does, a cap sized from the tip and the gap between strings (`PluckCap`, `PluckBetween`), past
its string's far side (the string's thickness counts: a fingertip here is half a gap in radius, a string up to a
fifth of that), with the string across the cap (`PluckBeside`). The thumb lies along the strings, so less of it comes
through (`ThumbCap`), or its last bone stood in the strings beside its own. `PluckPast` is gone.
`tools/Fretbuzz.Shots --song <file> --fingers --check`: Dust in the Wind 3 frames where a tip jumps (3 before any of
this), 0 off its string; Money for Nothing 0 (1), 42 where a tip's middle is further than its radius from its string
(5; worst 1.14 radii: the thumb, whose middle is kept back on purpose, at hard strokes). `--toward` shoots a
song's stills in the other facing. Seen in stills of both facings, not in play. In the
"toward" facing the solid tips show their nails as white blocks: not looked into.

**Nails** (2026-12-03, the white blocks on solid fingertips in the "toward" facing). The nail was a patch over the
far half of the last bone, a third of the way round it, mixed 80 % toward white: on a see-through hand a soft
highlight, on a fingertip drawn solid a white block. It has a nail's shape now for every hand (`BodyBatch`'s
shader: narrower than the finger, its base curved) and is a plate a little lighter than the skin (50 % toward the
nail's colour). Seen in stills of the picking hand in both facings and of the fretting hand, not in play.

**The index walking between two strings at one fret** (2026-12-03, looked into after `LieAcross` went). In the
pull-off run after Hurricane's solo lick (43.4 to 44.4 s: 15 to 12 on each string down the box) the index lifted off,
arced over and came down on each next string, pressing only at the pulled-off note itself: `PlantAhead` could not
have it down earlier because a change of string counted as a lift and a landing (135 ms). A hand rolls the fingertip
over there (section 4b, "Barres"). Now a change to the string beside it at the same fret, between notes closer
together than a calm change of string (`HandTiming.CalmHop`, 0.5 s), is a roll (`HandTiming.Rolls`, `RollOver`
60 ms, `Way`): the finger stays pressed and its tip goes over. It is drawn as one fingertip all the way, not as a
finger laid across both strings: the first version did that for the moment in between, and the bar across two
strings flashed up as the barre the user had asked to be rid of (and joints snapped: 230 frames). Not a roll:
barres, harmonics, dead notes, slides, a bend's helper, a hammered arrival, a finger that pulls off, a string a
lower note wants; with more time the finger is lifted and placed anew as before. The index is planted 29 ms before
each pull-off of that run now (not at the first note of the pair: it is on the string before until then).
Hurricane's lead `Shots --check`: 0 out of shape / 0 off-fret / 1031 jerks / 88 starts or stops / 132 snaps (before:
1032 / 92 / 142); `Takes --motion` unchanged (62 hurried, 13 at the note); the sample's agreement unchanged
(71.00 % per fret: the plan's fingers are the same). Test `A_finger_rolls_to_the_string_beside_it_at_its_fret`.
Stills of the run only (`Shots --song <Hurricane> --at 43.54,43.58,43.60,43.62,43.66`), not seen in play.

**A one-frame kick of the hand at Hurricane's first muted note** (2026-12-03, seen by the user in play; 29.83 s,
just after the dead note at 29.65 s, where the index comes behind the ring finger's bend). The palm is an average
over ±150 ms, but it is brought nearer its place at once when a pressing finger would be more than `PalmShort`
short of its string. Here the index, a bend's helper squeezed into the fret behind another helper, doesn't get
to its place even with the palm at its own place: the moment it pressed (within one frame), the palm leapt all the
way there (0.16 units toward the camera), which helped nothing, and came back over the next frames. The catch-up now
counts from how far short the fingers are with the palm at its place: it only moves the palm as far as that brings
a finger nearer. The frame's move is 0.08 now, among 0.03 before and 0.01 after: **halved, not gone** (the finger's
press still comes on within a frame, and the catch-up answers it). Hurricane's lead `Shots --check`: 0 / 0 / 1017
jerks / 88 starts or stops / 130 snaps (1031 / 88 / 132); Money for Nothing with the fingers 1429 / 67 / 252
(1453 / 76 / 258); Wanted Dead or Alive 434 / 5 / 82 (435 / 5 / 82). `Shots --song <file> --check --trace` lists
the knuckles' move per frame.


## 17. Does the plan need the hand's model? (2026-12-03; an experiment on `plan-reach`, numbers only)

Asked by the user once the hand's anatomy was a project of its own (`Fretbuzz.Body`): the plan decides fingers by
distances along a string (`HandReach`), and doesn't know whether a hand can make the posture.

**How much goes wrong today.** `tools/Fretbuzz.Shots --song <file> --check` lists the passages where a pressing
finger can't reach its string even with the drawn palm at its fitted place. Hurricane's lead: 9 passages (166 of
13,609 frames), none short by more than 2.6 mm; Money for Nothing with fingers: 10 (79 frames), at most 2.5 mm;
Wanted Dead or Alive (Guitar Pro, no chart fingers): 1 (162 frames, 2.4 mm); Dust in the Wind: none. Two of them
are the plan's doing:

- Hurricane 29.85-32.2 s: a double-stop bend (ring and little finger at 10) with the index and the middle finger
  both behind it at 9 on one string; the index doesn't get there.
- Wanted Dead or Alive 196.6 s: a G chord fingered with the little finger on the low E, the middle finger on the
  high e and the ring finger kept on the B string between them: the hand crossed over itself. A cost for this
  exists (`Crossed`, "on one fret, the higher string under the lower finger") and loses to keeping the ring finger
  down.

**A model of its own for the plan: tried, not good enough.** `Charts/Guitar/Hands/Reach/GripReach` places the
fingertips of a grip on a flat neck in millimetres, fits a palm to them (four unknowns, the reach terms and a
relaxed hand's place) and says what the fingers still miss by (`tools/Fretbuzz.Takes --fingering <song> [--blind]
--grips`). Against the drawn hand's fit it is wrong both ways: with every fingertip fixed in its fret it refuses an
open A chord's three fingers in one fret; with the fingertips free along their frets it passes the crossed G chord
(fingers go through each other in it) and refuses an open D chord (4.2 mm), which the drawn hand holds without
trouble. The drawn hand's fit has what it lacks: the neck's wood, how curled a pressing finger may be, the wrist,
fingers lying across strings. A second, smaller copy of that fit is a second truth, and a worse one.

**What follows.** The plan should ask the same fit the view draws with, which means moving `FrettingFit` and the
neck's geometry (`NeckGeometry`, `NeckShape`) below Views, so that Charts can call them: a cleanup of its own, to
be planned. `GripReach` and `Takes --grips` were removed again; the listing of unreachable passages in
`Shots --check` stays.

**The two faults, fixed as what they were.**

- *The G chord was an importer fault.* The search chose the natural fingering (2-1-3-4) and then paid `BrokenSlide`
  for it at the next chord, seven seconds later: Guitar Pro's tied notes are merged into one long note, and the
  merged note kept its tie flag (`Technique.LinkNext`), so the next note on its string, whatever it was, counted
  as its continuation. That flag is read in more places than the plan: the judged notes (`PartNote.TiedFrom`: no
  attack was expected of the note after a tie), the synth and the picking hand (not struck), the ringing string.
  `AlphaTabImporter` now clears it on a merged tie. Guitar Pro and MusicXML charts only; Rocksmith's links are
  the chart's own.
- *Helpers stay in the bend's fret* (the user's wish: there if they fit, a fret behind only when they don't). A
  fret's room for helpers is counted on the bend's own string, fingertips pressed together
  (`HandReach.Helpers`: 85 % of a fingertip's width each [EST]); a finger on another string at that fret takes
  none of it. Hurricane at 30 s: the middle finger stands behind the ring finger in fret 10, the index alone in 9
  (before: both in 9).

Figures (before → after). The sample, blind: agreement 83.17 % (unchanged), a finger per fret 70.95 → 71.00 %,
technique violations 5 → 0, lint swaps 260 → 253, tucked 189 → 181, hops 5 → 1. Wanted Dead or Alive (Guitar
Pro) `Shots --check`: jerks 496 → 476, unreachable passages 1 → 0, lint swaps 43 → 36, tucked 40 → 32, hops
4 → 0. Hurricane's lead: 0 out of shape / 0 off-fret / 1170 jerks / 36 starts and stops / 98 snaps (96) / 51
twitches; its nine unreachable passages remain (the bend at 30 s still by 2.1 mm). Money for Nothing with fingers:
1683 jerks (1681), 267 snaps (265), 126 twitches (125), unreachable passages 10 → 11. Dust in the Wind unchanged.
Stills of Hurricane at 30.5 s only; not seen in play.

**A note taken anew where the chart moves the hand (2026-12-03).** From the user's look at Hurricane's films
(185.36 s: the 22nd fret on the high string under the ring finger, straight after that finger's bend on the
string beside it; "the little finger should take that"): the chart says the same, its hand position is 19 for
that note and 20 for the bend on it that follows. The plan preferred the little finger for the note by itself and
lost it by 0.06 to the cost of changing fingers on a note struck again (`Restruck`, `Guide`). Where the chart
itself moves its hand position between the two, neither is charged now: the chart says the note is taken anew.
Hurricane: the little finger, then the ring finger for the bend. The sample with the charts' positions: lint swaps
253 → 257, tucked 181 → 178, the rest unchanged; blind planning isn't touched.

