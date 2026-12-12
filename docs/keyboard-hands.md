# Keyboard hands: fingering and ghost hands on the keys

Asked for by the user (2026-12-03): the keyboard has no fingering and no ghost hands as the guitar has; plan and
build them, on the hand the guitar's hands already use. Decisions: [ADR 0024](adr/0024-keyboard-hands.md). The
keyboard itself: [keyboard.md](keyboard.md). The hand: [hand-anatomy.md](hand-anatomy.md),
[ghost-hands.md](ghost-hands.md).

Sources are marked as in [fingering.md](fingering.md): **[R]** read in the original, **[F]** read through a
summarising fetch, **[S]** a search snippet only, **[EST]** no source, an estimate to tune by eye. Nothing marked
[S] or [EST] is a fact.

## 1. How a piano is fingered

### Spans between fingers

The base of every rule-based planner is Parncutt, Sloboda, Clarke, Raekallio and Desain, *An ergonomic model of
keyboard fingering for melodic fragments* (Music Perception 14/4, 1997) **[R]**. For each pair of right-hand fingers
it gives six spans in semitones, from the lower-numbered finger to the higher: the smallest and largest that are
practical (possible at a tempo), comfortable and relaxed. Negative spans are the thumb under a finger or a finger over
the thumb.

| Pair | MinPrac | MinComf | MinRel | MaxRel | MaxComf | MaxPrac |
|---|---|---|---|---|---|---|
| 1-2 | −5 | −3 | 1 | 5 | 8 | 10 |
| 1-3 | −4 | −2 | 3 | 7 | 10 | 12 |
| 1-4 | −3 | −1 | 5 | 9 | 12 | 14 |
| 1-5 | −1 | 1 | 7 | 10 | 13 | 15 |
| 2-3 | 1 | 1 | 1 | 2 | 3 | 5 |
| 2-4 | 1 | 1 | 3 | 4 | 5 | 7 |
| 2-5 | 2 | 2 | 5 | 6 | 8 | 10 |
| 3-4 | 1 | 1 | 1 | 2 | 2 | 4 |
| 3-5 | 1 | 1 | 3 | 4 | 5 | 7 |
| 4-5 | 1 | 1 | 1 | 2 | 3 | 5 |

The left hand is the mirror image: the same table with the spans' signs turned **[R]**. The paper rounds to whole
semitones "for simplicity" and names the weakness itself: a semitone is not a distance (E to F is a white key's
width, C to C♯ about half of it), and a hand has a size. Jacobs (2001) replaced semitones by key distances for that
reason **[S]**. RiffRind keeps the table as the paper gives it and turns it into millimetres through the keys'
places (section 3), scaled by the player's hand size.

### The paper's twelve rules **[R]**

Points of difficulty per pair or triple of consecutive notes; the fingering with the fewest points wins.

1. **Stretch**: 2 points per semitone beyond MaxComf or below MinComf.
2. **Small span**: per semitone below MinRel, 1 point with the thumb, 2 without.
3. **Large span**: per semitone above MaxRel, 1 point with the thumb, 2 without.
4. **Position-change count**: over three notes, where the first and third are further apart than their fingers'
   comfortable span: 2 points for a full change (the middle note is the thumb's, lies between the two, and the outer
   two are past the practical span), 1 for a half change.
5. **Position-change size**: the semitones by which the first and third are past the comfortable span.
6. **Weak finger**: 1 point for each use of finger 4 or 5.
7. **Three-four-five**: 1 point when 3, 4 and 5 follow each other in any order.
8. **Three to four**: 1 point for 3 followed by 4 (4-3 was 45 % more frequent than 3-4 in 30 000 sight-read notes).
9. **Four on black**: 1 point for 3 and 4 in a row with 3 on white and 4 on black.
10. **Thumb on black**: 1 point, 2 more if the note before is white, 2 more if the note after is white.
11. **Five on black**: 2 points if the note before is white, 2 if the note after is.
12. **Thumb passing**: 1 point for a pass on one level (white to white, black to black), 3 where the finger is on a
    white key and the thumb goes to a black one.

The model is for one-voice fragments; it forbids the same finger on two different consecutive notes and says nothing
about chords, repeated notes or held notes. What RiffRind adds for those is in section 4 and is **[EST]**.

### What statistics say

Nakamura, Saito and Yoshii, *Statistical learning and estimation of piano fingering* (Information Sciences 517,
2020; arXiv 1904.10237) **[R]** fingered 150 pieces by several pianists each (the PIG dataset: 309 fingerings,
about 100 000 notes) and trained hidden Markov models on them. Two pianists agree on about 71 % of a piece's notes
(least in Bach, most in Chopin): **no planner can be "right" on more than that**, and a match with any of the
pianists is the fairer measure. Their figures over 30 test pieces:

| Method | Any one pianist (M_gen) | The closest pianist (M_high) | Some pianist, per note (M_soft) |
|---|---|---|---|
| A pianist against the others | 71.4 % | 79.1 % | 90.8 % |
| HMM, third order | 64.5 % | 71.0 % | 85.5 % |
| HMM, first order | 61.7 % | 68.3 % | 82.8 % |
| Neural networks | 61.3–61.5 % | 66.1–66.2 % | 82.5–82.8 % |
| A rule-based search (Balliauw's, on the 14 pieces it finished) | 56.7 % | 62.4 % | 78.2 % |

So a rule-based planner in the mid-50s to low 60s against one pianist is the state of the art's lower half, and one
at 65 % matches the best published model.

### The PIG dataset is not used

Its page (beam.kisarazu.ac.jp/research/PianoFingeringDataset, read 2026-12-03) says "Only nonprofit, academic use is
allowed" and hands the download out after a registration. RiffRind is not academic research, and a registration is
the user's to make, so **the dataset was not downloaded**; the user chose it as the reference before its terms were
read. (A reader for its files, written from the paper and never run on a real one, was removed in cleanup 5.)
Measured here instead: the
textbook fingerings in the tests, and fingered public-domain scores through the MusicXML importer (section 6).

## 2. How the hands sit and move **[EST]** unless marked

- The forearm lies about level with the keys and in line with the hand; the elbow hangs a little in front of the
  keyboard. The wrist is level, neither dropped nor raised.
- Fingers are curved; 2 to 5 play on their tips' pads, the thumb on the side of its end bone near the nail, lying
  nearly along the key.
- White keys are played in the front half; a black key further in. With a short finger (1 or 5) on a black key the
  whole hand moves in, which is why the paper's rules 10 and 11 charge for it **[R]**. The hand has one line across
  the keys (`KeyTouch`): its short fingers play on it, the long ones 12 mm further in, and a long finger reaches a
  black key from the front. The line is planned through the whole part (`KeyHandMotion.Lines`): as near the front
  as each moment's keys allow, moving in and out as slowly as that lets it (it comes back to the front in about
  2 s). So a hand with its thumb on a black key in a passage stays in for the passage and plays its white keys
  between the black ones.
- The thumb passes under the palm while the finger before it still holds; the hand travels on over it. A finger
  passes over the thumb the other way. Past the practical spans the hand lifts and shifts.
- A key goes down about 10 mm **[S]**; a finger arrives over its key before the note and falls with the stroke.
- With the pedal down a hand may leave a key that still sounds.

## 3. The keys in millimetres

An octave spans 164 to 165 mm, a white key is about 23.5 mm wide at its front and a black key 13.7 mm **[S]**
(Wikipedia, *Musical keyboard*). White keys are about 150 mm long and black keys about 95 mm **[S]** (one site, and it
calls the measure "height"); a black key stands about 12 mm above the white ones **[EST]**. `Music.Keyboard.KeyLayout`
holds them; the plan and the view both read it.

## 4. The plan (`RiffRind.Charts/Keyboard`)

The plan reads a chart's pitches (`Chart.Sounds`), so any part a keyboard seat plays has hands, a guitar's too.
`KeyHands.Of(chart)` builds it once per chart, for the hand size of the chart's player (`PlayedBy.Hand`), and hangs
it beside the chart; there is no chart type of the keyboard's own (the plan preferred one; nothing needed it).

1. **`HandSplit`**: notes without a written hand are divided between left and right. A dynamic programme over the
   moments (notes struck together): at each, the keys from the lowest up to some point are the left hand's. Costs
   (all **[EST]**): a hand's notes further apart than thumb to little finger reach, more notes than fingers, a hand
   moving (free within four semitones, less after a second's rest), a hand coming in after two seconds away, a line
   changing hands, hands crossing, and a weak pull toward each hand's side of middle C. Written hands win.
2. **`KeyFingeringPlanner`**, per hand: every moment has its candidate fingerings (fingers in the keys' order, so no
   crossed fingers inside a chord; only those the written fingers allow), and the cheapest path through them is the
   fingering. A step looks two moments back (a change of position shows over three notes) and at what every finger
   still holds. Costs (`KeyFingeringPlanner.Costs.cs`): the paper's twelve rules in its points, and what it leaves
   out, all **[EST]**: two fingers down at once past their span (15 + 3 a semitone), a legato step no two fingers
   span (16 + 0.5), the same finger on two keys in a row (14 in a line: the paper forbids it), a key struck again
   (the same finger when slower than 0.18 s, a change when quicker), leaving a held key (6; 0.5 with the pedal down),
   2 points on top of the paper's for any pass of the thumb, the little finger's weakness halved. Difficulty between
   two moments fades with the time from letting go to striking (all of it up to 0.08 s, 30 % from 0.7 s; with the
   pedal down the hand may let go at once), and counts half where one of them is a chord and 3 % between two chords
   (a chord is fingered by its own shape). Then figures that come again (four single notes with the same steps on
   the same colours of keys) take the fingering they had most often, and the path is found once more.
3. **`KeyHandMotion`**: where every finger is at a time, in millimetres on a real keyboard. A finger is over its
   key before its note, falls and takes the key down with the stroke, holds it as long as the note is written, and
   lets go earlier for its own next key or when another finger has to play a key the hand doesn't span from it.
   Off a key a finger goes with the hand: its way to its next key is a way within the hand, on the shared
   `HandTiming.Move`. The hand's place (`Home`) stays where it is as long as its fingers get to their keys from
   there: half a white key either way for a finger, three white keys under the hand and three and a half away from
   it for the thumb. So in a scale the thumb passes under first and the hand follows; a finger going over the
   thumb takes the hand with it. A hand with nothing to play for five seconds fades out.

Not built as separate passes: `KeyHandIntent` (the motion reads the fingering directly) and a lint class of its own
(`KeyFingeringReport.Lint`).

Tests (`KeyFingeringTests`): the right hand's C, D, E, G, A major over two octaves up (1-2-3-1-2-3-4-1-2-3-1-2-3-4-5)
and C major down, F major (the thumb off the B flat), a B flat major scale (no thumb on a black key, not starting on
the thumb), five-finger positions in both hands, triads and their inversions in both hands (1-3-5, 1-2-5, 1-3-5),
octaves, a broken chord over two octaves, a held note fingered around, written fingers kept, ties, the hand split
(a bass under a melody, a line in one hand, a wide chord in both, a tenth for a small hand), and that no finger
plays two keys in a row in any major or harmonic minor scale of either hand. The motion: a pressing finger on its
own key all through its note, no leaps, never two fingers down on one key, the thumb at its key before it plays,
nothing allocated.

## 5. The hands in the view (`RiffRind.Views/Keyboard`)

`KeyboardView.Hands.cs` and `.Hands.Placement.cs`. The keys are drawn in a real keyboard's proportions now
(`KeyLayout`'s millimetres: the black keys' fronts 50 mm behind the white keys', 12 mm up, 10 mm of travel; the
white keys are drawn 94 mm long), so the hand of `RiffRind.Body` fits them at 23.5 mm to a white key.

- The plan's fingertips are the targets. **`KeyFit`** places the palm for them (`LeastSquares`, as the guitar's
  `FrettingFit`): every finger's tip where its joints get it (`HandSolver.Miss`), the thumb's within its length of
  its base, curved fingers, a wrist in its range against an elbow in front of the keyboard, home (level, the
  knuckles 50 mm over the white keys' front). A finger that presses or is coming down counts fully, one only on
  its way 15 %.
- The palm goes along the shared `PalmPath` through its places 0.75 s around, and is brought from there toward the
  moment's own place as far as it takes for the pressing fingers to reach (the guitar's catch-up, written again
  here: it is not lifted).
- Fingers are bent onto their keys by `HandSolver.Touch`, free ones go along (`Follow`), the thumb by `Oppose`. A
  pressing fingertip the joints leave more than 2 mm off its key is put there whatever the knuckle has to do
  (`HandSolver.Reach`, the thumb too) and counted as out of shape.
- The key under a pressing ghost finger goes down with it. The skin is `HandBody`, a `BodyBatch` per hand, the
  forearm fading out toward the player; the camera looks a little further down with hands shown.
- Finger numbers: on every bar where it is struck, and over the pressing fingertips. Notes take their hand's colour
  from the plan (parts without written hands are coloured too).
- `KeyboardView` is an `IHandProbe` (`ProbeHand` chooses the hand), so `tools/RiffRind.Shots --only keys --check`
  measures it like the guitar's hand.
- Options: `Hands`, `HandSize`, `FingerNumbers`; settings `KeyboardViewSettings.GhostHands` / `FingerNumbers` (on
  by default); the hand size is the profile's (`Profile.Hand`, shared with the guitar). The page:
  `KeyboardLookScreen` (Profiles → Keyboard look, a keyboard's Gear page, `--screen keyslook`; `--screen look`
  opens it when the first gear is a keyboard), with the demo as its preview.

## 6. Measured (2026-12-03)

Nothing here was heard or played; the hands were looked at in stills only.

**The plan against written fingers.** Eight fingered public-domain scores (github.com/musetrainer/library, "Public
domain MusicXML files"; in `~/Music/RiffRind/Songs/Keyboard`, not in the repo; listed in
`tools/keys-fingering-sample.txt`), planned without their fingers:

| | Notes with a written finger | The plan gives the same |
|---|---|---|
| All | 1645 | 51.2 % |
| Left hand | 372 | 50.5 % |
| Right hand | 1273 | 51.5 % |

Per piece from 41 % (Chopin's Nocturne op. 9/2) to 71 % (The Entertainer's second part). These are not PIG's
figures (section 1): an editor writes a finger where the choice is not obvious, so the written notes are the hard
ones, and there is one fingering per piece. The lint over the same 13 841 notes, planned blind: 112 legato steps
with one finger on two keys, 105 legato steps no two fingers span, 111 thumbs onto a black key from a white one,
165 notes without a finger (more keys at once than a hand has fingers), no crossed fingers.

**The hands** (`Shots --only keys --check`, each hand by itself, 30 frames a second):

| | Out of shape (passages) | Fingertip off its key (frames) | Jerks | Twitches | Snaps | ms a frame |
|---|---|---|---|---|---|---|
| Demo, left | 0 | 0 | 8 | 2 | 19 | 0.75 |
| Demo, right | 1 | 0 | 20 | 9 | 82 | 0.74 |
| Für Elise, left | 73 | **17** | 649 | 276 | 694 | 1.19 |
| Für Elise, right | 56 | 0 | 402 | 268 | 893 | 1.18 |
| Canon in D (easy), left | 29 | 0 | 168 | 109 | 392 | 1.10 |
| Canon in D (easy), right | 16 | 0 | 121 | 40 | 356 | 1.10 |

The plan's rule was "a pressing fingertip on a key other than its note's: must be 0". It holds on the demo and on
Canon in D and **does not hold on Für Elise's left hand** (17 frames, at 79 s, 82 s, 103 s, 132 s, 169 s: chords
struck right after a leap). The many passages out of shape on real pieces are mostly the thumb stretched away from
the hand (a sixth between thumb and index, which the paper's table calls comfortable): the drawn hand does not
open that far, so the thumb is put on its key out of shape.

**The guitar is unchanged**: `~/.cache/riffrind/keyboard-hands/compare.sh after`: song dump, effect hashes, synth
WAV, fingering score and check, theory listing the same; the 240 guitar stills pixel-identical. The 301 lesson
stills differ by the focus highlight of one button when all lessons are shot in one run; the build from before
this work shows the same difference on this machine today, and a unit shot by itself is pixel-identical with
either build (not the code; not found what).

### From the user's play (2026-12-03): the Little Fugue's left hand stayed down

A guitar part played on keys (Rocksmith's "Little" Fugue in G minor): when the right hand took the line over, the
left stayed on its keys, fingers down. Its notes have no written length, and a finger kept such a note for 35 % of
the time to *its own* next note, which was 76 s away. Now: a share of the time to the hand's next note, 0.6 s at
most (`KeyHandMotion`, `Unwritten`). Two more things on the way: a hand that rests for 1.5 s or more while the other
plays within six white keys of it fades out (`Yields`, `Crowded`), and a line changing hands costs 14 instead of 2
in `HandSplit` (the fugue: 4 changes of hand in 270 s; it still hands the line to the right hand at 32 s, at an
octave's leap, because the rest of the piece lies higher). `Takes --keys <file> --fingering --motion t1,t2` lists
the hands' poses at moments. Checked in the listing and in stills of 33.4 s and 35 s; not seen in play.

### From the user's play (2026-12-03): Für Elise's hands in one place

Where both hands alternate on D♯5 and E5 (32 s) they were drawn through each other. Now they are stacked. The plan
decides (`KeyHandMotion.FindStacks`, `KeyHandPose.Over`): hands whose middle fingers are nearer than 4.5 white keys
share a place (thumb beside thumb they are that far apart), wholly from 3; for a whole stretch of it one hand is on
top, the one that came from further away (the left hand up from the bass here), the right where neither did. The
upper hand plays 14 mm further in on its keys, the lower one 7 mm nearer their front. The view (`KeyFit`'s home):
the upper palm 32 mm higher and 30 mm further in, over the lower hand's fingers, the lower one 12 mm toward the
player; the lower hand is drawn first. All [EST]. Für Elise's `--check` after it: off-key frames unchanged (17
left, 0 right), the left hand's jerks 649 → 696. Stills of 32.1, 32.5 and 33.5 s only. Both hands were the
same translucent colour; each now takes a third of its notes' colour (`docs/highway-look.md`; stills only). Open: the left hand rests on top for 2.5 s after
its last note there instead of leaving for the bass at once.

### From the user's play (2026-12-04): Canon in D's left hand jumps (at 14 s)

The left hand plays F♯2 A2 C♯3 F♯3 with 5 4 2 1, then G2 with 5 while the thumb still holds F♯3. Each key had its
own depth by its colour and finger alone: the little finger and the thumb on their black keys 62 mm in, the ring
finger on A 32 mm in, then the little finger on G 20 mm in. The palm went in and out by up to 19 mm with every
note, and at 14.37 s the thumb (in, on F♯3) and the little finger (at the front, on G2) asked for a hand that
doesn't exist: the fit had two answers and went from one to the other in a frame (10 mm along, 9 mm in), a
pressing finger 42 mm short of its key. Section 2 already said "the whole hand moves in"; only the one finger did.

Now the hand has a line (section 2). Measured with `Shots --only keys --song <file> --check`, before → after:

| | Canon left | Canon right | all eight pieces, both hands |
|---|---|---|---|
| frames where the hand jerks | 52 → 12 | 108 → 102 | 20850 → 17431 |
| twitches | 53 → 26 | 13 → 21 | 3292 → 2297 |
| starts or stops at a stroke | 15 → 0 | 4 → 3 | 1090 → 466 |
| joint snaps | 287 → 241 | 351 → 302 | 27730 → 24292 |
| a pressing finger can't reach (passages) | 31 → 31 | 15 → 15 | 1839 → 1592 |
| pressing finger drawn off its key (frames) | 0 | 0 | 558 → 468 (the Ballade's) |

At 13.1 to 14.6 s the left palm's largest step in a frame is 0.03 of a key in or out (was 0.50). A first version,
in which a long finger on a black key also brought the hand in, put the thumb and little finger of an octave with
a black key between them (the Turkish March at 101.25 s: B2, G♯3, B3) further in than a spread hand has them, and
drew a finger off its key in two frames: a long finger reaches its black key from the front, as before.
Music with white keys only is unchanged. **Seen in two stills (13.9 and 14.35 s), not in play.**
**Seen by the user in play (2026-12-04): "Miles better! Looks good".**

## 7. Not built, and where it deviates from the plan

- **PIG was not used** (section 1); the reader for it is gone (cleanup 5).
- **The taught scale fingerings are not a habit of the plan.** The left hand goes up C major 4-3-2-1-3-2-1-4-3-2-1...
  with the thumb on F and B where methods teach 5-4-3-2-1-3-2-1 (thumb on G and C); harmonic minor scales start
  2-3-1 in places. Each pass is clean (the tests assert that), but a teacher would mark it.
- **The drawn hand opens less than the plan's spans allow** (above). Either the fit should ask the thumb's own
  joints (tried: the palm then compromises and both fingertips leave their keys, so it was taken out again), or the
  reach table should be the drawn hand's.
- A thumb that plays on its side edge: the thumb is brought to its key with `HandSolver.Oppose`, as it is brought
  to a guitar's neck. No new solver in `RiffRind.Body`.
- Not lifted from the guitar: the palm's catch-up and the palm samples' ring (both written again in
  `KeyboardView`), `HandPlacement.Emit` (the keyboard forces more than the index and calls `HandBody.Emit`).
- No `KeyboardChart`, no `KeyHandIntent`, no separate lint class (section 4).
- The demo has no new scenes (an arpeggio, a part without written hands); its seven show the plan.
- `Shots --flicks` is not wired for the keyboard (the measure takes the probe; the films' driver is the guitar's).
- The pedal is read (MIDI controller 64, MusicXML/Guitar Pro pedal marks) and used by the plan; it is not heard and
  not drawn.
- Unmeasured: the hand split against written hands, small and large hands, the classical repertoire beyond the
  eight scores, whole-frame time at full size.
- The Look page's passage chooser showed "Scale" on the first frame of a screenshot where "Everything in turn" was
  expected; not looked into.
