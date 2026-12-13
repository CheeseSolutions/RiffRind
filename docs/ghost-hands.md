# Ghost hands

Asked for by the user (2026-11-27): translucent hands on the highway that show a plausible, recommended way to
play the chart: which finger frets which note, when the hand shifts, how the fingers prepare, which hand taps, how
the notes are picked. For beginners and intermediate players; for left- and right-handed players. On by default
(`ViewSettings.GhostHands`, Profiles → Ghost hands). Merged into `main` 2026-11-28; the decisions are in
[ADR 0017](adr/0017-ghost-hands.md).

Decided with the user: **stylized hands built in code** (rounded segments, no art assets, no dependencies) and a
**picking hand that floats at the bridge-side edge of the picture** (the real bridge is rarely in the picture) and
comes onto the frets for taps.

## How it is built

```
Songs (model)  →  Game/Hands (plan, built once in ChartData)  →  Views (pose per frame)  →  Render (BodyBatch, CapsuleBatch)
```

- **Fingering** (`RiffRind.Game/Hands`, stage G2): a finger and a hand per note and the hand's positions over
  time. The chart's own data wins where it has any (`Note.Finger`, `ChordShape.Fingers`, `HandPosition`,
  `ShapeSpans`); the rest is worked out by dynamic programming over hand positions (stretch, shifts against the time
  available, hammer-on chains, slides keep their finger, bends prefer the ring finger).
- **Motion** (stage G3): keyframes per finger: press, lift, travel at a realistic speed, arrival a moment before the
  note, free fingers hovering over their fret; fading out in long rests.
- **Picking** (stage G4): strokes from the chart where it has them (the importers drop pick direction, picking finger
  and which hand taps today), else from rules (down on the beat, alternate by subdivision).
- **Pose** (`Views/Body`, since Hands 4): an anatomical hand, angles per joint inside their ranges, positions from
  one forward-kinematics function; see the last section, [hand-anatomy.md](hand-anatomy.md) and ADR 0020. (The
  sections below up to Hands 4 describe the rig before it, `HandRig`: three bones per finger in one plane.)
- **Drawing** (Render): `BodyBatch` draws a hand as one smooth body: rounded segments (a radius and an opacity per
  end) that melt into each other where they meet, found per pixel by walking along the line of sight to the surface
  of the blended segments (a distance field, one triangle over the picture, bounded by a sphere around the body).
  Fingers grow out of the palm without seams, and a translucent body shows one surface. `CapsuleBatch` (instanced
  rounded segments as meshes) draws what the hands press and hold: the fingertip pads and the pick, before the
  hands, so they show through them.

## Stage G1: the look (2026-11-27)

What is there: `BodyBatch`, `CapsuleBatch`, `HandRig`, `HighwayView.Hands.cs`. The fretting hand takes the pose of
the notes being played from the chart's own fingers and hand positions (a finger without one is guessed from the
hand position) and eases between poses; the picking hand only follows the string. No planning yet: timing,
preparations and strokes are G2–G4.

**First try, rejected by the user ("very inhumane", "disjointed"):** separate tubes per finger bone, no palm, no
thumb, fingers nearly straight and reaching in from the bottom of the picture. The user also wants the fingertips
toward the player, as a setting.

**Second try, rejected by the user:** one smooth body per hand, hanging over the strings from above at 60 % of
real size, with a setting for the direction. The user couldn't tell its orientation ("upside down?") and saw joint
angles no finger has. The user's rule: the wrist is under and behind the neck, the palm toward the neck.

**Third try, rejected by the user:** the hand held the neck from under it, but stood in front of the strings, its
back to the camera: "the head of the hand, not the palm side", not what a player holding the guitar sees.

**Fourth try: the perspective is accepted by the user** ("perspective now looks good"), who asked for the palm in
the picture and noted that fingertips sat a little below their strings. Since then:

- **Room under the strings**: with the hands on, the camera looks further down (`HandRoom`) and the board in front
  of the strings reaches further toward the player (`HandBoard`). The fingers' bases, the knuckles' creases and the
  thumb are in the picture; the palm proper is still mostly below its edge. The price: the highway's far end is
  higher in the picture, under the section heading.
- **The palm is tilted 57° away** (`PalmTilt`): the fingers leave the knuckles away from the player and curl back.
  Less tilted, a finger on the strings nearest the hand needed its knuckle bent backward beyond what a knuckle
  does, was stopped by the limit and ended below its string.
- **80 % of real size**, so that more of the hand is in the picture.

After the user's next look ("keep as is" for the palm; a power chord's fingers crossed and split in a way no hand
does; the thumb lay over the index; the picking hand belongs at the right extreme):

- **Fingers sharing a fret lie side by side in it**, the lower finger nearer the nut (a power chord's ring finger
  and pinky had the same place along the neck and crossed).
- **A free finger stays where a relaxed hand has it**, between its neighbours and never crossing them: the hand's
  place along the neck is fitted to its pressing fingers. (Free fingers hovered over the frets of a hand position
  worked out from the lowest finger, which put the middle finger on the index.)
- **The thumb rests well to the nut's side of the index.**
- **The picking hand is at the very edge of the picture on the bridge's side**: the pick just inside it, the hand
  mostly past it.

**Fifth try (2026-11-27), a misreading, undone:** after the user's photo of their fretting hand I turned the hand
around in depth (palm behind the neck, nails toward the viewer). Wrong: "I should see a translation, not a mirror
image". The fourth try's orientation stands: the player's own hand moved onto the screen, seen from where the
player sits (thumb and palm nearest, fingers on the strings' far side). What the user had read as nails on the
wrong side were the bright pad marks; they are now small dots in the string's colour. From the photo, kept:

- **The neck's edge rests where the fingers begin**: the knuckles are just past the highest string's edge
  (`KnucklesPast` 14 mm, was 30; 10 mm since), so less of the fingers hangs below the strings; fingers at full thickness.
- **A pressing fingertip is always on its string and fret**: where the joint limits stop a finger short
  (`HandRig.Flex` false), the knuckle gives instead (`HandRig.Reach`); the hand drops from the edge when a string
  is closer than a curled finger gets.

The look as accepted:


- **The picture looks at the neck from the player's side, through it.** The wrist is under the neck and toward the
  player, the palm faces the player, the thumb lies on the neck's back (nearest, its nail toward the player), and
  the fingers go around the highest string's edge to the strings' far side and press them toward the player: one
  sees their pads. That edge is the bottom of the strings with the low string on top, else the top.
- **The fretting hand is drawn over the picture**, whatever is in front of it: the highway's board lies where the
  neck's back and the palm are.
- **Skin**: two fine creases around each joint, and nails on the backs of the fingertips (`BodyBatch.Add`'s
  `creaseA`/`creaseB`/`nail`). Nails tell the back of a finger from its pad: the fretting fingers show none, the
  thumb shows its own.
- **Fingers bend only as a real hand's can** (`HandRig.Flex`): sideways at the knuckle by at most 24°, at the
  knuckle between 17° back and a right angle toward the palm, the two outer joints together and toward the palm
  only. A tip no such finger reaches is missed, not forced; the hand comes further around the neck until its
  furthest fingertip is in reach.
- 80 % of real size (the fingers 85 % as thick of that), a quarter wider, as the highway's frets are for its string gap.
- No direction setting: the string order decides. Profiles → Ghost hands switches them on and off.
- A pad in the string's colour marks where each finger presses, seen through the hand; the pick likewise.

Known rough: the palm proper is below the picture's edge; the picking hand is a fist at the picture's edge, its thumb and the fretting thumb not bound by the
joint limits; a chord's gems at the now line hide the pads under them; a barre is one fingertip on its furthest
string; the hand doesn't turn toward the frets it stretches for.

Cost: each hand is a pass over the pixels inside its bounding sphere (up to 64 steps of about 20 segments); not
measured yet, to be measured in G3 with both hands moving and two seats.

## Stage G2: fingering (2026-11-27)

`RiffRind.Game/Hands`: `FingeringPlanner.Plan` → `ChartData.Fingering` (a finger per note, which notes the picking
hand taps, which fingers are the chart's own, the hand's positions over time). The ghost hands and the technical
tab's finger digits read it, so charts without fingers (Guitar Pro files mostly) get them.

How it works: the notes struck together are an event; each event has the ways a hand can hold it (a position of
the index finger and a finger per note) with a price, and a dynamic programme finds the cheapest path through them.

- **The chart's own fingers** are the only way to hold an event when every fretted note has one and a hand can
  hold them like that (no higher finger on a lower fret, one finger on one fret, a hand's span).
- **Chords of three and more fretted notes** without fingers get a chord book's (`ChordFingerings.Assign`).
- **One or two notes**: a finger per fret from every position that reaches them; one fret below the index or above
  the pinky is a stretch (the index stretches more gladly: three notes a string with whole steps are 1-2-4).
- **The chart's hand positions** (Rocksmith anchors) pull the hand to them.
- **Between events**: a shift costs mostly for lifting the hand at all (one shift of three frets, not three of
  one; the first version priced only the distance and crept down the neck a fret at a time: 80-84 % agreement),
  more the less time there is for it and nearly nothing after a rest; a slide carries the hand along for free and
  keeps its finger; hammer-ons and pull-offs stay in one position on different fingers; a finger hopping to
  another string in a hurry costs; bends and vibrato want the ring finger.
- Tapped notes are the picking hand's; open strings take no finger.

**Measured** with `tools/RiffRind.Takes --fingering <song> --score`, which fingers every part without the chart's
fingers and hand positions and compares:

| Song / part | Fingers as the chart's | Hand within a fret of the chart's |
|---|---|---|
| Rock You Like A Hurricane / Lead | 89.2 % of 836 | 97.2 % of 1344 |
| Rock You Like A Hurricane / Rhythm | 89.4 % of 1729 | 97.8 % of 1837 |
| Rock You Like A Hurricane / Lead 2 | 87.2 % of 704 | 97.2 % of 1228 |
| Rock You Like A Hurricane / Bass | (none in the chart) | 98.4 % of 448 |
| Technique Tour / Lead (fingers from our own generator: a weak reference) | 80.0 % of 50 | 80.9 % of 110 |

`--fingering <song> [track] [--from s] [--to s]` lists a passage: string, fret, finger (* = the chart's own) and
the hand's shifts.

Not yet: fingers held while their notes ring (a finger is free again at the next event), held shapes
(`ShapeSpans`), the thumb unless the chart gives it, barres as such (a barre is one finger on several notes),
which hand taps when the chart says (the importers drop it; G4).

## Stage G3: the fretting hand in motion (2026-11-27)

`RiffRind.Game/Hands/HandMotion` (`ChartData.Hands`), built once from the fingering; `At(time, ref HandPose)` per
frame allocates nothing. Per finger a list of holds (start, end, string, fret, the fret a slide ends on); from them:

- **A finger presses at its note** and comes down 35 ms before it.
- **It leaves for its next note calmly** (since 2026-12-02, `HandTiming.Move`; docs/fingering.md, section 16):
  it stays down until its own note is done (its written length, or a third of the time to its next note), then
  goes over 2.2 times the quickest way where there is the time (the quickest: 50 ms plus 30 ms a fret and 15 ms a
  string), to be over its place up to 100 ms before it comes down. With less time it is quicker, down to the
  quickest. The same note again: it never lifts. A lower note on its string (a pull-off) takes it off; with
  nothing coming within a second it lets go 0.6 s after its note and relaxes. (First version: it lifted 85 ms
  before every note, also the one it was already on; found by the user on a repeated fret 9. Until 2026-12-02 it
  stayed pressed until the last moment it could still dash from: found by the user in play.)
- **It goes along with its slide**, eased as the highway draws the tail.
- **With nothing to play for a second it relaxes** (hangs where a relaxed hand has it) and goes to its next note
  half a second before it.
- **The hand shifts** between the fingering's positions just before each is needed, and **fades out** when nothing
  is played for two seconds (both hands).

In the view (`HighwayView.Hands.cs`) the hand is where the pose puts it, without the first look's easing; a
pressing finger goes with its string where a bend or a vibrato pushes it (the same `StringPulls` the string is
drawn from).

- **A planted finger lets go when the hand moves on without it**: another finger takes a place this one can't
  stay behind (a higher finger on a lower fret, further than a hand spans).

`tools/RiffRind.Takes --fingering <song> [track] --motion [--from s --to s]` scans the motion for what the eye
only glimpses: fingers moving more than half a fret in 5 ms, and pressing fingers that cross. Hurricane: lead 6
jumps and 2 crossings (19 crossings before planted fingers let go), lead 2 7 and 1, rhythm and bass none. What
is left is where the chart leaves a finger less time than it needs, and slides passing a planted finger.

After the user's captures of the solo (two fingers stretched to unreal lengths during the slide to fret 15; the
neck seemed to rest on the fingers' first bones, not on the palm):

- A planted finger also lets go for a finger whose **slide** will pass it (the ring finger stayed on fret 10
  while the middle finger slid to 15: the hand was stretched over five frets).
- In the view no fingertip is further from its place in the hand than fingers spread, and the pressing fingers
  say where the hand is (one on its way has little say).
- **The knuckles are at the neck's edge in depth too** (`KnucklesNear` −2 mm: they were 12 mm toward the player,
  so the first bones ran under the neck), and **the palm is nearly solid** (`PalmOpacity`), so one sees where the
  hand is under the neck.
- `tools/RiffRind.Takes --fingering <song> [track] --poses --from s --to s` prints the pose every 50 ms.

**The palm is one piece** (asked by the user: it was a tube from the wrist to each knuckle, which read as the
fingers' bones going on): five thick bars across the hand from the knuckles' row to the wrist, melting together.

**Tapping** (asked by the user for Hurricane's solo, 2026-11-27): the chart's tapped notes are the picking hand's
(`Fingering.Tapped`); `HandMotion` moves one finger of that hand as it moves a fretting finger (`HandPose.Tap`:
onto the neck half a second before the first tap, staying while taps follow within a second, off the string when
the fretting hand's next note on it comes: the pull-off). In the view the picking hand fades from the strings at
the picture's edge to a hand on the neck that comes in from the bridge's side over the lowest string's edge, its
index on the tapped note (`DrawNeckHand`: the fretting hand's mirror image across the neck; a third `BodyBatch`).
The fretting hand's fingers stay down under a tap. Not yet: which finger taps, taps the chart doesn't mark
(the importers drop the fretting hand's taps; stretches no hand makes are not turned into taps), several
tapping fingers.

Not yet: barres and muting fingers laid flat, the arc of a travelling finger off the string, a pull-off's sideways
flick, the picking hand (G4). The draw cost is still unmeasured.

## Stage G4: the picking hand (2026-11-27)

`RiffRind.Game/Hands/Picking` (`ChartData.Picking`): the strokes of a pick, built once; `At(time, ref PickPose)`
per frame (where the pick is across the strings, whether it goes through them, the palm mute).

- **Picked** are the notes that aren't hammer-ons, pull-offs, taps, or run into by a tie or a linked slide. Notes
  struck together are one stroke over their strings (a strum takes 12 ms a string longer).
- **The stroke**: the chart's own where it says; else down when there is time (notes 0.22 s apart and more), and
  in a faster run down on the even places of the beat and up on the odd ones, counted in the run's note length
  (sixteenths: down-up-down-up from the beat; a run entering off the beat starts up).
- **Tremolo** swings the pick over its string as long as the note lasts (13 strokes a second).
- **Palm mute**: the hand comes down toward the bridge, a pale bar across the strings where its heel lies; it stays
  down between muted strokes.
- Between strokes the pick lifts and goes to the side its next stroke starts from.

Model and importers: `Note.Stroke` (Guitar Pro pick strokes on single notes; Rocksmith's pick direction from SNG
and XML, where only "up" (1) says anything: every note carries 0), `Technique.FretHandTap` (Guitar Pro's
left-hand tap: such a note is the fretting hand's). Hurricane's lead has no up-strokes of its own, so the rules
are **not measured against a chart**; a Guitar Pro file with written strokes would do it. Fixed on the way: the
Rocksmith XML reader took `slap="-1"`/`pluck="-1"` (the toolkit's "not set") as set.

`--fingering` lists the stroke per note (v down, ^ up, * the chart's, ~ tremolo, m palm muted).

Not yet: fingerstyle and bass (index and middle alternating), slap and pop, the pick's tilt, strums that leave
strings out, sweeps (one stroke over notes on neighbouring strings in a row), hybrid picking.

## Shapes, not notes (2026-11-28)

The user's critique after G4, on Wanted Dead or Alive's acoustic part and the end of Hurricane's solo: harmonics over
one fret were fingered one by one, the hand was late for the chord after them, sixths down the neck had a new fingering
at every pair, the picking around a D chord found "weird individual fingerings instead of just holding the D", a double
stop under one finger showed the finger on one string, and the picking hand came back late from a tap. One cause for
most of it: the planner fingered events, and a hand holds shapes. Rebuilt around that:

- **What rings is held.** An event's candidates finger the notes still ringing (let ring, or sustained; at most three)
  together with the ones struck, by enumeration (`Enumerate`: every assignment of up to four notes, fret order kept,
  barres, stretch). Dropping a ringing note costs (`LetGo`); a held note keeps its finger. `Fingering.HeldUntil` tells
  the motion how long each finger stays down.
- **A shape slides.** A shift with the same fingers on the same strings is cheap (`GuidedShift`), another finger on a
  string the hand moves along costs (`Guide`, `Reshaped`): sixths keep the G string's finger all the way down.
- **The same note, the same finger**, the more so the more of the shape stays (`Restruck` × the notes in common).
- **Chord book and habits.** A full chord takes the chord book's fingers (`ChordFingerings.Assign`); other ways are
  offered at a price, so a sus4 out of a held chord adds the little finger instead of re-fingering. Then a second
  pass: the fingers of the song's full chords are its habits (`Habit`), and notes picked one by one out of a chord
  follow them. A barre by another finger than the index costs more.
- **A chord struck where a slide ends** is formed anew (the sliding finger needn't stay).
- A hold's position counts from its lowest fret (squeezed fingers no longer pull the hand a fret down).
- **Motion:** one finger on two strings is a barre (`FingerPose.Barre`, drawn lying across, a pad mark per string);
  harmonics over one fret on neighbouring strings are one finger, touched briefly; the hand shifts early when there
  is time (it used to cross eleven frets in 0.4 s while the fingers were already reaching); the tapping hand is back
  at the strings 40 ms before its next stroke.

Blind agreement with Hurricane's own fingers (`--fingering --score`; `--list` prints the disagreements, `--blind`
lists the blind plan):

| Part | Fingers | Hand within a fret |
|---|---|---|
| Lead | 98.6 % of 836 | 96.1 % of 1344 |
| Rhythm | 100.0 % of 1729 | 100.0 % of 1837 |
| Lead 2 | 98.3 % of 704 | 95.7 % of 1228 |
| Bass | (none in the chart) | 78.1 % of 448 |

(The hand figures aren't comparable with G2's: the position is counted differently now. The bass's hand is worse:
open.) Wanted Dead or Alive (no fingers in the file), read from the listing: harmonics 1-1, sixths 2 on the G string
with 3 or 1 on the high E, the D as 1-3-2 throughout with 4 added on the high E's 3rd fret; no jumps, no crossings.

Open: a single note picked before its chord has been seen can still take the "wrong" finger of two good ones; the
planner runs twice at load (its cost is not measured on its own; `--score` over Hurricane, which plans every part again blind, took 1.7 s as a whole before the second pass).

## The right hand in one piece, the left hand moving as one (2026-11-28)

The user after the round above: the picking hand's posture is odd (a photo of a pick held: the thumb flat over the
pick, the point sticking out past its side); a tap is the index reaching out; in a pick scrape the pick is slanted;
the right hand "goes spastic", jumps back several times and teleports at the end of its parts; the left hand is
jumpier than natural down the sixths of Wanted Dead or Alive; natural harmonics are touched on the fret wire.

- **The right hand's flicker** was a rule fighting a pose: the tap finger was made to be "back for the next
  stroke" per stroke, so after a tap its presence went up and down with every picked note that followed. Now the
  picking hand's time on the neck is planned once (`HandMotion.Visit`): taps with no stroke between them (and not
  more than `Idle` apart) are one visit, with one way there (after the stroke before, at most 0.4 s) and one way
  back (in time for the next stroke). `HandPose.Tap.Placed` rises once and falls once (a test counts the turns).
- **A dead note "tapped"** (Hurricane's solo ends its tapping with one: low E, fret 22, sliding to 7) is a pick
  scrape: `FingerPose.Pick`. The view takes the picking hand itself onto the neck for it, the pick slanted along
  the string, and along the slide.
- **A tap** is drawn with the index reaching out and the other fingers curled in (`DrawNeckHand(lone:)`).
- **The pick grip** (`DrawPickingHand`): the forearm comes from the bridge's side over the bass strings, the back
  of the hand faces the viewer, the index is curled with the pick on the side of its last bone, the thumb lies
  nearly straight over the pick along the strings, the other fingers are a loose fist. The palm is solid like the
  fretting hand's. The pick's point is a string gap's width inside the picture's edge, so the grip is in the picture.
- **The left hand lurched** because each finger left for its next note at its own time (one finger of the shape
  jumped, the hand followed it, then the next). Now, at a shift of the hand's position, every finger that isn't
  where the new position has it, or whose next note is elsewhere soon, lets go at one moment (after the last note
  before the shift, at most `ShiftLead` 0.3 s ahead) and goes along, to hover over its next note. A finger with
  time to spare moves over up to 0.15 s instead of dashing and waiting.
- **Natural harmonics** are touched over the fret wire (`FingerPose.Wire`), not behind it.

Checked in the pose listing (`--fingering --poses`, which now prints the tap finger) and on screenshots; not yet
by the user in motion. Open: the picking hand is drawn behind the strings and the other two over them; a tap that
slides (Hurricane: 17 to 24) is followed as the chart has it.

**After the user's next look (2026-11-28):**

- **The picking hand was on the wrong side**: its pick pointed away from the camera. The picture looks at the guitar
  from the player's side, through the neck (the fretting fingers are on the strings' far side and press toward the
  viewer), so the picking hand is beyond the strings too, its palm and the pick's point toward the viewer; it is
  drawn over the picture like the other hands. (The first grip was also a left hand's: back to the viewer, thumb up.)
- **Fingers lingered on a chord left ringing** until the last moment and then dashed (Wanted Dead or Alive: the
  Dsus2 before the sixths, twelve frets in 0.1 s). A shifting hand now leaves as early as the way is long
  (`Travel`, up to 0.45 s, plus a margin), and an open string before the shift doesn't keep it: only the last
  fretted note does.
- **A finger lying across strings** bent backward sharply at its end joint. The hand now drops back from the neck's
  edge until that finger is nearly straight (the index and little finger may bend back a little, the others less).

**Snapping (2026-11-28, the user: "spastic and unnatural" in slow play; a barred harmonic snaps the hand there
and back; a finger lingers on the high E's 1st fret after the descent).** The causes were switches, not speeds:

- A finger lying across strings was on or off (`Barre` only while it pressed), and since the round before it took
  the whole palm with it. Now the pose's `Barre` eases in as the finger comes and out as it leaves, the view rolls
  the finger flat by that amount (`Lying`), and the palm's drop-back is weighted by it.
- Other on/off switches in the drawing are gradual too: fingers sharing a fret make room as the other arrives,
  the "put the tip on its string anyway" fallback blends in with the press, the cramped-hand drop is weighted.
- **The palm has weight** (since Fingering 2's fourth round a function of the song's time: the average of its place
  over 150 ms before and after, `HighwayView.PalmAround`; fingering.md, section 13. What follows is the first form):
  its knuckles follow where the fingers want them over `PalmLag` (60 ms of the song;
  not across a seek). The fingertips stay exact.
- **Fingers leave with the hand**: one that had let go of its note earlier waits over its place until the hand
  shifts (`Hold.Leave`), instead of setting off alone and stretching the hand over a dozen frets.
- **A finger done with its note lets go when the playing goes on without it** (the next note struck after its own
  ended; a note left ringing gets a second). A note left ringing is kept in the held shape for long only when the
  same note comes back on its string (`RingLongest`), else for a second (`RingOnce`): the F on the high E after the
  descent is let go, the D shape is still held.

Seen in motion by the user afterwards: "all looks good".

**Room for the picking hand, a lower fretting hand (2026-11-28).** The user: the picking hand regularly collides
with the fretting hand; middle and ring look crossed in the sixths of Wanted Dead or Alive's intro.

- With the hands on, the camera frames the frets played plus `PickRoom` (2.2 units along the neck) on the bridge's
  side, and may slide that much past the board's end: the picking hand has that part of the picture to itself.
  The price: a slightly wider picture (smaller frets).
- A finger pressing the string next to the hand's edge was curled into a ball right at its knuckle (the hand only
  dropped away until the tip was 0.38 finger lengths from the knuckle), with the neighbour reaching over it to a
  string further in. The hand now drops until it is 0.6 finger lengths away: an arched finger, not a balled one.
  Judged from the geometry; the crossing itself was not caught in a still.

## Before the merge (2026-11-28)

The user: all looks good; review it, tidy up, apply what is known of hands. An independent review of the branch
found no crash and no per-frame allocation, and these, all fixed:

- A barring finger with another note soon stood up in one frame (the same snapping as before, in the one path the
  round before missed).
- A slide that outlasts the notes after it left the hand's position at the slide's end.
- The stroke after a tremolo was counted from the tremolo's end (always "down" by accident).
- The picking plan was searched by where strokes begin, which isn't in order when a wide strum follows a note.
- A tap on a string stopped the search for the note that frees the finger below it.
- A chart that fingers only some notes of a group lost those fingers.
- Pads took a neighbouring string's colour in a wide bend (the view guessed the string from the geometry; it is
  told now).
- A one-string part had no direction for the picking hand.
- Dead code and stale comments; one set of easing curves (`RiffRind.Game.Easing`) for the motion and the drawing;
  `HandPose`'s indexer without `Unsafe`; the building of `HandMotion` no longer quadratic in the notes.

Anatomy added: each finger spreads sideways as far as it does on a hand (`FingerBones.Spread`: index and little
finger freely, middle and ring about half), and a free finger hovers lower beside one that presses (the fingers
share tendons, ring and little finger most).

**Cost**: 1.0-1.1 ms a frame with the hands, 1.0 ms without (one seat, Hurricane's lead, this machine). A hand that
is faded out is not drawn.

**The thumb and the pick (2026-11-28, the user: the thumb "looks like an unnaturally long finger" with three
moving sections; the pick should look like a pick).** The thumb was a finger with three free bones (92 mm of it).
Now its first bone is what it is on a hand, the ball of the thumb: inside the palm, as thick as the palm, webbed
to the index's side, and it only swings a little toward where the thumb is wanted (`HandRig.Oppose`,
`ThumbSwing`). Two short thick bones are free, with one joint (`ThumbBend`). A place they don't get to is
pointed at. The pick was a cone; it is a standard pick's outline now (`PickOutline`: bowed sides, round shoulders),
flat, drawn over the hand that holds it (`ShapeBatch`), and it leans toward the low strings (`PickLean`) so that
one sees its face coming down onto the string rather than its edge end-on.

**The pick among the strings (2026-11-28, the user: it was drawn over all the strings).** The pick is a flat shape
in the picture's space now (`Render.FlatBatch`: coloured triangles, depth-tested), its edge thin capsules: the
strings in front of its body hide it, its point comes through between them at a stroke (`PickThrough`), and the
thumb lies over it.

Looked into, and not glitches of the hands:
- The tap "sliding 17 → 24" in Hurricane's solo is the chart's (an unpitched slide out of the tap, then the pick
  scrape from 22 down to 7). `tools/RiffRind.Takes --chart` lists slides now.
- The gems that vanish at Hurricane's double stop are a missed sustained note's (the screenshots are taken with
  nobody playing); the same with the hands off.
- The seven "jumps" `--motion` counted in Hurricane's lead are the solo's own leaps (12 frets in 0.16 s, 5 frets
  between two sixteenths). A rushed finger now leaves its note after half a touch, which gives it a little longer
  for the way; the tool's limit is 0.75 fret per 5 ms. Two leaps are still counted (5 frets in 0.12 s): the hand
  is as fast as the chart asks.

**A free finger pulled across a pressing one (2026-11-28, the user: a severe crossing at the start of Hurricane's
second solo, index on the 12th fret and ring on the 15th).** The hand is stretched there, and the rule that keeps
a free finger near its place in the hand pulled the little finger back across the ring finger. A finger that
isn't pressing now keeps to its own side of every finger that is, by as much as that one presses (no switch).
In `HandMotion`, a finger taken along by one shift keeps that moment when a later shift would take it too.

**Open:**
- With the low string at the bottom (not the user's setting) the fretting hand comes over the strings from above
  and lies over the notes arriving; its palm is cut off there. Never judged by anyone.
- Bass: fingerstyle, slap and pop are drawn as a pick; the planner's positions agree with the chart's 80 % of the time.
- The thumb doesn't fret; harmonics are touched at the wire but pressed like notes otherwise.
- Wait mode and practice speed: the hands follow the song's time, which is what those change; not looked at.
- The three hands each compile the same shader.

## Stages

| Stage | What | State |
|---|---|---|
| G1 | Look: smooth body, rig, the player's own view | accepted by the user |
| G2 | Fingering planner, `--fingering` dump and agreement score, finger digits in the tab | done |
| G3 | Fretting hand in motion | done, accepted |
| G4 | Picking hand: model fields, importers, strokes with a pick | done, accepted |
| G5 | Tapping, harmonics at the wire: done. Thumb, fingerstyle, slap/pop, the low string at the bottom: open | |

## The chart's held shapes, and hands that keep them (2026-11-28)

The user, after importing every Rocksmith DLC: the Rocksmith chart of Wanted Dead or Alive is fingered wildly where
the Guitar Pro file is fine (switches around the D variants, the run of sixths); Black Hole Sun's three notes on one
fret are one fingertip going from string to string instead of a barre; arpeggiated power chords should be a hand
that stays, with only the picking going through it; in Hurricane a bend and the next string at the same fret (10)
are one finger, where a player bends with one and takes the other note with the next.

One cause for nearly all of it: **Rocksmith writes an arpeggio as single notes without fingers and a handshape over
them** (`Track.ShapeSpans` → `Track.Shapes`: "x x x 12 12 12, fingers 1 1 1", "x x x x 10 10, fingers 3 4"), and
the planner never read the handshapes. Its anchors then said "a finger per fret from here", which puts two notes
on one fret under one finger and takes a D chord's high string from the middle finger.

- **Held shapes** (`FingeringPlanner.HeldShapes`): a note inside a shape's span, on a string the shape frets, at
  its fret, has the shape's finger (as if the chart had written it on the note: `FromChart`). The hand is where
  the whole shape has it, whichever note is played. The shape's notes count as ringing until the shape ends, so
  the notes played around it are fingered with the fingers that are free (pinned: the DP can't re-finger or drop
  them). `Fingering.HeldUntil` runs to the shape's end, `HeldFrom` from its start (every finger of the shape comes
  down at once, not each at its note; not while its string still plays something else, and a slide starts at its
  note), `LiesFrom`/`LiesTo` say which strings a finger of the shape lies across.
- **Motion**: a finger whose hold the fingering keeps (a held shape, a note left ringing) and that gets another
  string at the same fret lies across both: a barre that stays, instead of a fingertip hopping. Where a finger
  gains or loses strings between two notes it rolls onto or off them just before the note (it used to be a barre
  for the whole hold, also while the string still played something lower, or to snap).
- **Bends**: a finger that bends one string doesn't hold another still (`BendBarre`), and after a bend another
  finger takes the next string at the same fret (`BendHop`). Hurricane's passage has the chart's shape (ring bends,
  little finger above); without the chart the planner gives middle and ring.
- **A chord's note picked alone** takes the chord's finger with the hand where the chord has it (`Habits.Near`: the
  chord just before or after, within 8 s); before, the D chord's high string alone was "the index finger's, a
  finger per fret", or cost a shift of the hand. A hold without the index finger may also count as a fret further
  up (`Tucked`).
- **Chord to chord a fret apart** (F to D) is formed by the fingers, not a shift of the hand (`NearChord`), and
  isn't priced as a shape sliding along the neck. The D after an F used to keep the F's middle finger and lay it
  across three strings.
- **Fingers stay in fret order from note to note** (`Crossed`), on one fret the lower string has the lower finger
  (`Order`); neither into a chord, whose fingers are all placed anew.
- One ringing note may be let go for the note struck (its finger may be the one needed), not only all of them; a
  finger other than the index doesn't lie down just to keep a note ringing (`LaidLater`).

**Measured.** Blind (no chart fingers, anchors or shapes, as a Guitar Pro file is planned) over 18 songs of the
DLC library (every 60th, plus the three above; 39 334 fingered notes): fingers as the chart's 85.9 → 86.8 %, hand
within a fret 96.8 → 96.9 %; Black Hole Sun's lead 47.4 → 80.8 %; Hurricane's lead 98.6 % as before (hand 96.1 →
99.0 %). `--fingering --check` over the same songs: 52 → 26 faults (crossings, jumps, barres over a string sounding
lower), most of the rest jumps in passages faster than a finger travels and slides the check misreads. The Guitar
Pro Wanted Dead or Alive: "nothing found" as before; its sixths are 2-3 and 2-1 throughout now, the D after the F a
D shape.

The listing (`--fingering <song>`) prints the chart's shapes and anchors between the notes, bends, slides,
sustains, and how long a finger is held ("held until", "down from").

Checked in listings, the pose table and stills (Black Hole Sun at 30 s: the index across three strings; Hurricane
at 30.3 s: ring and little finger on fret 10), then played by the user: "really nice improvement, satisfied with it". Open: blind agreement is far
lower on other songs than on Hurricane, which the costs were tuned on (chords the chord book fingers differently,
dyads); a non-index barre the planner chooses itself for notes that ring; Guitar Pro arpeggios without let-ring
marks are still fingered note by note.

## Finger labels and a livelier picking hand (2026-11-28)

Asked for by the user: the coloured fingertip beads were hard to read in the colours around them, and the picking
hand was stiff.

- **Finger labels** (`HighwayView.DrawFingerLabels`): every pressing finger gets a white disc with a dark rim and
  its number (1 index to 4 little finger), drawn in screen space over everything (`ShapeBatch.Capsule`, then the
  digit in the text batch). A finger lying across strings is a white bar over them with its number in the middle.
  A tapped note gets "T". The size follows the gap between the strings at the hand.
- **Pull-offs flick** (`FingerPose.Flick`, `HandMotion`): a hold let go for a pull-off (the next note on the string
  is marked as one, and every tap that a fretted note follows) flicks toward the floor (the higher strings' side)
  and off the string over 90 ms. A tapping finger also cocks well off the string before it strikes.
- **Strokes** (`Picking`): each stroke speeds up into its strings and follows through past them (up to 1.1 strings,
  0.35 palm-muted), instead of starting and stopping at full speed. `PickPose` has `Swing` (the pick's speed and
  direction), `Arm` (0 wrist, 1 forearm: strums of four or more strings) and `Rest` (the hand comes away between
  strokes that are far apart).
- **The picking hand** (`DrawPickingHand`): the forearm follows the pick slowly (`WristLag`). With single notes the
  hand turns about the pick so that the wrist makes the stroke, while strums move the whole arm. The hand rolls with
  each stroke and relaxes, with looser fingers, while it rests.
- **Palm mute**: the hand comes further into the picture (`MuteIn`) and turns down about the grip until its heel
  (a new part of the body, halfway up the palm on the little finger's side) rests on the strings. They move a
  little toward the fret wires under it (`HeelShift`: 45 % of their height over the wires) but are not pressed down;
  pressing down is the fretting hand's job, as the user pointed out (`HeelDepth` in `HighwayView.Press.cs`; the
  strings are drawn before the hands, so they show last frame's heel). The fingers curl closer, the strokes get smaller, and a pale band lies where the heel stops the
  strings.
- **Tapping hand** (`DrawTappingHand`, its own rig since the user's second look: the mirrored fretting hand was "an
  odd posture" with a confusing thumb): the hand points along the neck toward the nut, palm to the strings, the
  forearm from the bridge's side. The index reaches out and down to the note, the other fingers are curled into a
  loose fist over the strings, and the thumb rests on the neck's edge by the lowest string as an anchor. Going onto
  the neck and back it is one hand that changes its posture (`HandFrame`: both postures' bones, blended as it
  moves), not one hand fading into another.
- **Pre-bends** (user: "the string bends by itself and then the finger holds on"): a pre-bent note's finger is
  down `HandMotion.PreBendDown` (0.42 s) before the note, as early as it is free, and the highway lets the string
  rise only once it is (`HandMotion.PreBendFrom`), so that the finger bends it up and holds it.
- **Helper fingers** (`HandMotion.AddHelpers`): a bend by the middle, ring or little finger is pushed by the
  fingers below it too, each on the same string a fret lower per finger (at most two), when they have nothing else
  to do from 0.25 s before the bend to 0.15 s after it. They press and let go with the bending finger and rise with
  the string, a little less than it (`Pushed`: the string rises toward the bend). Not on slides, barres, harmonics
  or dead notes. The fingering plan (the technical tab's digits) doesn't know them: they are motion, not fingering.
- **Finger numbers as a switch of their own** (`ViewSettings.FingerNumbers`, on by default; Profiles → Highway look
  → Finger numbers): with the ghost hands at the fingertips, without them in the middle of the note's fret from
  the fingering plan (`HighwayView.ChartFingerLabels`: while the note is held, fading in just before it, along with
  slides and bends; one finger at one fret on several strings is a bar; taps are T).

The catalog's group 8 (`tools/RiffRind.Shots --only hands`) has stills through a strum, palm-muted chugs, a picked
run, a tap and its pull-off, and a fretting pull-off. All of it is checked in stills only.

## Real proportions, helpers in one fret, held arpeggios (2026-11-29)

The user's feedback: the hand is too narrow (at the end of Wanted Dead or Alive's solo, index and ring a fret apart
on frets 3 and 5 looked strained, where any hand reaches easily); helper fingers in a bend spread over frets where
they fit in one; interval lessons ended up on the little finger; E to Em re-fingered the chord (see docs/learn.md
§16); arpeggiated chords were fingered note by note instead of held; and, for the highway, an arpeggio could show its
chord like a scale is shown.

- **The hand against the highway's frets.** The highway's frets are wider than a real neck's for its string gap
  (1.6 times low on the neck, 1.9 at the 12th fret, measured against the hand at `FrettingScale`), and the hand was
  only widened at its knuckles (`HandWiden` 1.25), not in how far its fingers spread: a finger per fret low on the
  neck had the index at its sideways limit. Now the fretting hand is posed on the neck squeezed along its length to a
  real neck's proportions around the hand (fingertips and all) and the posed body is stretched back
  (`HighwayView.Stretch`, `BodyBatch.StretchX`): it reaches the highway's frets as a hand reaches a real neck's. The
  palm is wider along the neck accordingly; the thumb rests 26 mm (was 34) before the index so it doesn't drift away.
  `TipGap` follows the same stretch. Checked in stills (Wanted Dead or Alive at 176.65 s, 178.65 s, 182.75 s).
- **Helper fingers in the bending finger's fret** (`HandMotion.AddHelpers`, `Room`): a fret of a real 25.5" neck
  holds as many fingertips side by side as it has 10.5 mm for: two up to the 10th fret, three up to the 3rd. The
  helpers fill the bending finger's fret first, then the one below (fret 5: middle in 5, index in 4; fret 14: 13
  and 12). The view already lays fingers sharing a fret side by side.
- **The guide finger** (a string keeping its finger while the hand shifts) counts only in quick changes
  (`GuideTime` 0.5 s, was 1 s): with time between, any finger may take the next note.
- **Held arpeggios** (`Game.Arpeggios`, `HeldChord`): the chart's arpeggio handshapes (Rocksmith marks them, the
  planner held them already), and, where the chart holds nothing, runs found in the notes: every string touched at
  one fret, three strings or more, at least four strikes, at least half of them single notes, no more than 1.2 s
  between them, within three frets; a lower string than any played so far starts the next chord. The run must lie
  on one of the chord book's shapes for the chord it sounds (`ChordFingerings.For`), and is held with that shape's
  fingers (the chart's own where it gives every one, as lessons do): sixths over an open string sound like a chord,
  but no hand holds them as one. Not on a bass. The planner holds them like the chart's shapes
  (`FingeringPlanner.Plan(arpeggios:)`, `HeldShapes(found:)`): every finger down from the first note
  (`HeldFrom`). In blind mode (as a Guitar Pro file is planned) the found shapes' fingers count too. The listing
  prints them ("found arpeggio until ...: Am frets x 0 2 2 1 0 fingers - - 2 3 1 -").
- **On the highway**, see docs/theory-labels.md: the arpeggio's notes as dashed outlines, its name under the heading.

**Measured** (blind, 15 songs of the DLC library, every 60th, plus Hurricane and Wanted Dead or Alive; fingers as
the chart's / hand within a fret / `--check` faults): before 80.65 % / 94.78 % / 558, after 80.65 % / 94.59 % / 558. Rocksmith charts mark their arpeggios, so little is
found there; first tries held strummed chords and bass lines as arpeggios (Voodoo Child dropped 67 → 62 %), hence the
half-single-notes rule, the chord book check and no search on a bass. Found arpeggios are fingered together with the
part's chords (`ChordFingerings.Together`): Wanted Dead or Alive's 12-string Dsus2 takes index and ring like the D
around it.

**Chord habits stay near their chords** (the user, Wanted Dead or Alive's solo start: frets 3 and 5 on the A string
under middle and ring finger): the second pass charged every note of the song whose finger differed from the one the
song's chords most often have on it, however far away the chord; the C(add9) 20 s before the solo has the middle
finger on the A string's 3rd fret, so every index there paid. A shape struck together (chords, power chords) still follows the
song's usual fingers (without it, Rise Above's G5 to A5 fell to 2-4 to spare the hand a shift: 89 → 63 %); a note
picked alone follows only the nearest chord within `HabitNear` (`Habits.Nearest`). The solo plays 1-3 now. Measured
on the sample: fingers 80.65 → 80.84 %, hand 94.59 → 94.68 %, faults 94 → 99 (helpers left down in a bend's fret
after it). `--check` no longer counts bend helpers sharing the bending finger's fret as two fingers on one note
(most of the 558 faults above).

Tools: `tools/RiffRind.Takes --fingering lesson:<id>[:<step>]` and `tools/RiffRind.Shots --song lesson:<id>[:<step>]`
list and shoot a lesson's exercise; `--score --no-arpeggios` measures without the found arpeggios. Seen in stills only
(P3.9's Am and G arpeggios, the bend at 178.65 s); not yet in motion by the user.

## How far the fingers reach (cleanup 3, follow-up 3)

(History: Fingering 2 dropped the classic rule; the reach is always a real hand's, `docs/fingering.md` §10.)

Asked for by the user: the classic rule (a finger per fret and one more, anywhere) stays the default, and a real hand
on a real neck is a choice per profile (Profiles → Highway look → "Fingers reach"). `Music.HandReach` holds both;
`FretHand.Fits`, the planner (`Enumerate`, `ChartFingers`) and `HandMotion`'s let-go pass ask it. A real hand of a
size reaches what the classic rule gives at its reference fret on a guitar (small 5th, medium 3rd, large 1st) as a
span in millimetres, on the instrument's own scale: fewer frets at the nut, more up the neck (capped at two more), a
bass's 1-2-4 low on its neck. Measurements are in `work/milestones/cleanup-3.md`; `--reach` in Takes' `--fingering` modes.
The drawn hand still stretches over the guitar's 648 mm neck (`RealNeck`). Not checked in play.

## Hands 4: an anatomical hand (2026-11-30)

Asked for by the user: free fingers looked spastic, hammer-ons and pull-offs unnatural, and the widened palm made
the fingers look like bones sticking out. Planned with them; research in [hand-anatomy.md](hand-anatomy.md),
decisions and deviations in [ADR 0020](adr/0020-anatomical-hand.md). **Checked in stills and by measurement only,
not seen in play.**

- **Why it looked that way.** The hand was posed on a neck squeezed to real proportions and stretched back by moving
  segment ends (`StretchX`): palm and finger gaps grew 1.6 to 1.9 times, the fingers stayed their width. Free fingers
  dashed to their next note and waited, were re-placed from the hand's centre every frame with hard switches
  (`Placed >= 0.5`), and each finger's joints were solved fresh from its tip. There was no hammer-on motion, and a
  pull-off let go at the note and shifted for 90 ms.
- **Fret spacing is the neck's** (`NeckShape.ScaleLengthMm`, `FretWidening`; Look → "Frets drawn wider", "Scale
  length"). At 0 % the frets are a real neck's and the hand is life-size with nothing stretched. That is the default
  since 2026-12-01 (the user's decision, from four moments of Hurricane shot both ways); 100 % is the classic highway.
  The scale length is a measure of the neck's shape like its radius (`docs/look-settings.md`, "Fret spacing").
- **The rig** (`Views/Body`): measured bones, joint ranges, fingers that fan when straight and converge when bent, a
  cupping palm, a thumb with a saddle joint. `Touch` arches a pressing fingertip or lays it flat, `Follow` moves a
  free finger with its neighbours, `Oppose` puts the thumb's pad on a point. The same rig and skin draw the fretting,
  picking and tapping hands; `HandRig` and `HandFrame` are gone.
- **The body** (`BodyBatch`, `HandBody`): fingers broader than deep with joints that read, a slab palm with the ball
  of the thumb, the heel and webs, groups so that fingers melt into the palm and not into each other. Over widened
  frets the whole body is stretched in the shader, the fingers' breadth spared most of it. Palm and forearm are
  fainter and the forearm shorter than in the first rounds: the board has to read through the hand.
- **The neck's back** (`NeckProfile`, `NeckGeometry.Back`): not drawn. The thumb rests on it past the middle, behind
  the middle for a barre, and hooks over the far edge while a string is bent (slower than a vibrato shakes).
- **Motion.** A finger with time to spare stays low over the place it let go of and sets off so that a calm move
  (2.2 times its quickest, 0.12 to 0.4 s) has it over its next place 0.1 s before it comes down. A hammer-on or tap
  cocks over its fret for 0.12 s and falls for 55 ms, faster and faster, lower when the notes come quickly. A pull-off
  drags its string toward the floor for 70 ms (drawn: the string goes along), lets it snap off on the note, goes on
  across and eases back over 0.2 s, staying low. In the view a free finger's bend is 60 % what follows its neighbours
  where that keeps the tip clear of the strings, a finger that doesn't press follows 80 ms late (reset on a jump in
  time, so stills are exact), idle fingers stay about 17 mm off the strings instead of 26.
- **Hand size**: the profile's (Look → "Fingers reach": small, medium, large) also sizes the drawn hand.

- **Where the palm is** (`HighwayView.Hands.Placement.cs`, second round, asked for by the user). The six corrections
  applied in order (under the fingers, in reach, not cramped, a barre's turn, a lying finger straight, short of the
  string) are one problem now: `FrettingFit` lists what a placement has to get right as terms that are 0 when it
  does, and `LeastSquares` finds the palm (along the neck, past its edge, toward the player, turned) that leaves the
  least. The terms: pressing fingers reach (the finger solver is asked, so the joints' ranges decide, not a rule of
  thumb), comfortably where that can be had; a barring finger's knuckle at its fret and far enough back to lie
  straight; knuckles, palm and wrist out of the neck's wood; the wrist within its range against the forearm; and a
  weak pull home. It goes on from the frame before (six steps), from a relaxed hand after a jump in time.
- **Wrist and elbow.** The fretting forearm runs to an elbow that goes along the neck with the hand's position, not
  with its fingers: the wrist takes up what the fingers do. The picking forearm keeps its line while the hand turns
  about the pick. (The first elbow tried put the forearm through the camera in one facing and the hand vanished:
  after a change to the arm, look at `--only facing`.)

Measured on Hurricane's lead (`tools/RiffRind.Shots --song <file> --check`, old → first round → with the solve):
passages with a finger out of shape 21 → 21 → 24 (the same moments, and the same worst ones: what the fingering
asks, not where the palm is); frames where the hand jerks 1348 → 1365 → 1338; the palm deeper than 1 mm in the neck's
wood: not measured → 1282 of 13613 frames, worst 3.8 mm → none; free fingers' way 3.27 → 1.46 → 1.50 units a second,
turns 4.34 → 2.55 → 2.70 a second, fastest 101 → 11.7 → 26 units a second (the string gap is 0.2). The old figures
are the old tip targets on the smaller hand, so that comparison is rough.

Stills: `--only anatomy` (the hand alone), `--only frets` (the three spacings), `--only hands` (ends with a
hammer-on and a pull-off, frame by frame), `--only facing`.

### Third round: the hand at a landing (2026-12-01)

The user, playing Hurricane: the hand jerked into odd angles where one motion holds several notes (the harmonics
at 54 s, the two-string bend that ends the solo). `--check` now counts **joints that snap** (a finger's joint or the
palm's place changing by more than 0.25 radians in a sixtieth of a second, `HighwayView.HandBends`): 789 frames
before. What it was, each fixed where it came from:

- **The palm was placed for the fingers that press, at the moment they press.** A finger over its place, about to
  play, counts as much as a pressing one (`claims`), and the palm is placed for the fingers' places *on* the strings
  (`_fingerOff`: hover and the string's way down to the board taken out). The hand is where its next notes are
  before they sound.
- **A finger over its string had another shape than the finger on it.** It is asked for its place on the string and
  lifted from the knuckle (`HandSolver.Lift`): landing turns the knuckle and nothing else.
- **A finger lying across strings had to lie on them with its last bone, squarely.** Any lying finger may go on
  past its last string (`mayPass`, as a full barre's does) and may slant along the neck (`Slant`), so a small
  barre is laid on from where the hand is. Sliding it needs no new hand.
- **The palm lagged a fixed distance behind.** It lags as far as its pressing fingers still reach
  (`PalmShort`), found between where it would be and its place: in a slide the hand goes with the finger.
- **A fingertip a hair short of its place gave up its arch** (`HandSolver.Touch` returned the unloaded finger):
  it arches as far as its joints allow whether the tip is met or not.
- A pressing finger rolling into a barre takes `HandMotion.Roll` (0.14 s) where there is the time, not 70 ms.

Hurricane's lead after it: joints snapping in 789 → 164 frames, passages with a finger out of shape 24 → 0, jerks
1338 → 1231, the palm never in the neck; free fingers 1.51 units and 3.03 turns a second, fastest 36 (26 before:
slightly worse). What still snaps: a fingertip turning into a barre under a held note (two or three frames), a
finger that arrives and lands within 50 ms in quick runs, the little finger at the end of its sideways range.
Checked in stills and by these numbers, **not seen in play**.

Open: what ADR 0020 lists as deviations (no wrist angles in the posture, the tapping hand's forearm);
with the low string at the bottom the hand still lies over the arriving notes, larger now that it is life-size;
Wanted Dead or Alive and the library sample were not rerun; only the placement's time was measured, not the whole
frame with hands.

## String forces (2026-12-01)

The hands answer to the strings' forces: helpers by effort, the thumb hooked by as much as a bend needs and part of
the palm's fit while it braces, the wrist's turn only as far as the thumb is over, loaded fingertips leaning, a hard
barre with the thumb behind it; the pick pushes its string aside before letting go and the ring follows the stroke's
force. See [string-forces.md](string-forces.md). Stills: `tools/RiffRind.Shots --only hands` (light, heavy and
double-stop bend, soft and hard strokes); `--song <file> --check` also counts the bracing thumb's misses.

## The palm's path, planned (2026-12-03)

Asked by the user after a one-frame jerk near Hurricane's first muted note: is the hand's movement planned, and
would planning all of it help? What is planned: the fingering, and each finger's place as a function of the song's
time (`HandMotion`). What is not: the palm, which the view fits per moment (`FrettingFit`), averages over ±150 ms
(`PalmAround`) and brings up at once when a pressing finger would be short of its string.

The hand's anatomy and solvers are a project of their own now (`RiffRind.Body`: `HandAnatomy`, `HandSolver`,
`LeastSquares`; no references), so the plan can ask the same hand what it reaches. Views keeps the skin
(`HandBody`) and the study. The plan doesn't use it yet.

Two changes, first built as switches beside the old way and measured against it, then kept as the only way at the
user's decision after playing with them ("by far the best version"); the averaged path, the cold-only fit and the
switches are gone (`PalmAround` is `HoverAround`: only the free fingers' string is still averaged):

- The planned path (`PalmPlanned`): the smoothest path (least bending) through the palm's places 0.75 s ahead and back, tightened
  where a pressing finger would be left more than 3 mm of palm short. (An average taken from the plan's hand
  position, "riding", was tried and is no better than either.)
- The followed fit (`StartFrom`): each moment's fit also starts from the moment before's answer and keeps it unless the cold one
  leaves 15 % less or gets the fingers nearer their strings. In a bend with helpers the fit has two answers about as
  good and the cold one flips between them (Hurricane 41.6 s: 16° in a frame).

`tools/RiffRind.Shots --song <file> --check` measures the hand. The sweep
gained: **twitches** (the hand speeds up and slows again within two frames: what the eye sees as a one-frame jerk),
the starts and stops sorted by what the plan does (slide, shift, press), those the palm's path adds (the moment's
own fit doesn't start or stop there), what the fit's leaps go with, the palm's travel, and how far pressing fingers
are short of their strings. In the app: `RIFFRIND_PALM=planned RIFFRIND_FIT=followed`.

| | twitches | starts/stops | snaps | fast frames | frames with a finger short |
|---|---|---|---|---|---|
| Hurricane lead | 302 → 79 | 90 → 39 | 129 → 112 | 1013 → 1170 | 72 → 50 |
| Money for Nothing, fingers | 493 → 130 | 63 → 52 | 254 → 272 | 1423 → 1694 | 14 → 5 |
| Wanted Dead or Alive (GP) | 61 → 22 | 5 → 4 | 82 → 90 | 433 → 505 | 0 → 0 |
| Dust in the Wind, fingers | 36 → 13 | 9 → 1 | 32 → 39 | 60 → 104 | 0 → 0 |

(The old way → the new, as first measured; the figures after the fixes below are at the end. 0 passages out of shape and 0 off-fret frames in all. About 0.1 ms a frame more.)

What was learnt:

- Most starts and stops are the music's: of Hurricane's 88, 57 are in charted slides (already eased, C2) and 28 in
  shifts. The palm's path added 22; planned + followed adds none.
- The fast-frame count rises with the planned path because the palm follows its fingers more closely (it travels
  454 of the fit's 478 units, the averaged one 411 of 525). It is not a measure of quality by itself.
- The plan checking reach would not remove jerks: 2 of 88 starts and stops follow a frame where a pressing finger
  can't reach. It is a correctness item (180 such frames in Hurricane).
- A catch-up that sets in gradually, and a path held closer than 3 mm, both made twitches worse.
- With the followed fit the palm depends on the moments before it (0.75 s of them are worked out after a seek, so a still
  is nearly, not exactly, the frame of play).

Open: the catch-up still goes with 51 of
Hurricane's remaining 79 twitches; the snapping joints are the fingers' own (not looked at here).

### The index that flickered in a bend lick (2026-12-03)

From the user's play with both switches on (Hurricane's intro solo, 41-43 s: the ring finger bends the G string at
15 four times a second while the index holds 12 on the string below): the index flicked sideways several times a
second. Its spread went from one end of its range to the other within a frame (-0.11 to +0.11 rad). The finger was
curled so far that its tip was behind its knuckle, where spreading doesn't move the tip sideways; the solver still
asked for all the spread a tip two millimetres beside the finger's plane wants, and the palm rocking with each bend
(by design, `BendFromWrist`) took the tip from one side to the other. `HandSolver.Unloaded` now spreads a finger
only as far as its tip is ahead of its knuckle (none under or behind it, all of it a quarter finger ahead). This
is in both variants, the default too. Also: the followed fit decides between two answers by one number (what the
fit leaves plus the reach terms four times over); the first rule had two conditions that took turns.

The passage after it (planned + followed): 17 twitches → 4, the palm brought up in 69 of 138 frames → 8. The four
songs (default → planned + followed): Hurricane twitches 274 → 54, starts/stops 94 → 38, snaps 124 → 98; Money for
Nothing 491 → 125, 66 → 51, 244 → 265; Wanted Dead or Alive 67 → 16, 2 → 0, 80 → 88; Dust in the Wind 39 → 12,
12 → 1, 36 → 43. 0 out of shape and 0 off-fret in all.


### The hand that twisted in the first bend (2026-12-03)

From the user's play, the same passage (41.5 s, where the bends on 12 and 15 start right after a slide down from
fret 22): the palm twisted from one side to the other in the middle of the first bend (-17° to +29° within four
frames). Past the heel the hand has the high grip, and `Brace = Bracing × (1 - High)`: the high grip lingered for
0.3 s and let go over 0.3 s more, so the thumb's brace for the bend at 41.49 came on from 41.55 to 41.8, during
the bend, and the palm's fit went from its unbraced answer to its braced one. A lingering grip now lets go in time
for the next push that needs the brace (`HandMotion.Gripping`, `braces`): the hand turns into the braced posture
between 41.27 and 41.45, as it arrives, and holds it through the bends. In the plan, so in both variants.

After all of it (`Shots --check`, the figures to hold or better after a change to the hands): Hurricane's lead 0 out
of shape / 0 off-fret / 1170 jerks / 36 starts and stops / 96 snaps / 51 twitches; Money for Nothing with fingers
0 / 0 / 1681 / 51 / 265 / 125; Wanted Dead or Alive (GP) 0 / 0 / 496 / 0 / 88 / 16; Dust in the Wind with fingers
0 / 0 / 105 / 1 / 43 / 12.

### A bend struck again is held (2026-12-03; numbers and one still, not seen in play)

From the user's play of Hurricane (the verse fill at 129-131 s, the solo at 42 s: the hand jerked for a frame or
two, several times): a bent note picked again and again is charted as short notes that are already bent when
struck. Between them the string settled (`StringRelease`) and rose again for the next one's pre-bend, four times
a second, and the palm, which bends from the wrist, went down and up with it; at the bottom of each dip the
planned path cut the corner and the catch-up brought the palm up within a frame. Nobody plays it so: the bend is
held and the string picked. `HighwayView.StringPulls` now keeps the string up between a bent note and a pre-bent
one at the same fret that comes while the string would still be on its way (within `PreBendLead`), going from
where the first left it to where the second wants it. Hurricane's lead: 42.2-43.3 s 3 twitches → 0 and the palm
still; the whole part 51 twitches → 48, the palm brought up in 260 frames → 252, 1170 jerks → 1169. The other
three songs unchanged. Left as it was: the first of these bends (41.37 s), where the helpers land within two
frames after a shift from the 19th fret (two knuckles snap), and the pull-off to the 12th fret inside the fill
(131.1 s), a move of four frames.

### Flicks: one measure for a hand that glitches (2026-12-03; being calibrated with the user)

Asked by the user: a check reliable enough that songs needn't be looked through by hand after every change.
`tools/RiffRind.Shots --song <file> --flicks [count] [--steps count] [--from s --to s] [--page]` (`Flicks.cs`)
walks a part at 60 frames a second and measures, per frame and per part of the fretting hand (the palm's place
and turn; each finger's tip, where it is on the screen, and its joints):

- a **flick**: how far the posture is from where the frames around say it should be (a parabola through the
  frames 2-4 away on each side, so a move, however quick, lies on it and a hop out and back within three frames
  doesn't), less what a lasting change explains;
- a **step** of the palm: the same, where the change stays (the palm has weight; a finger's step is a landing).

Highway units (a string gap is 0.2), moments closer than 0.15 s counted once, worst first, with what the chart
plays there. `--page` writes `flicks.html` into the folder: each listed moment as a film of the 19 frames around
it, slowed, with glitch / fine / unsure buttons whose verdicts collect at the bottom.

Against the three faults the user reported, each before and after its fix (Hurricane's lead):

| Fault | Measure | Before | After |
|---|---|---|---|
| A bend struck again dips (42.1-43.1 s, five times) | flick, ring finger | 0.07-0.09 each | none over 0.02 |
| The same in the verse fill (129.58 s) | flick, ring finger | 0.16 | none over 0.02 |
| The palm twists at the first bend (41.67 s) | palm step | 0.39 | 0.11 |
| The index flickers in the bend lick (29.5-37.6 s) | flick, index | 0.05-0.08, three | 0.03, 0.03 |

So it sees all three, the index flicker only just. What isn't known yet is what else it sees: the part as it is
has 233 flicks of 0.05 or more and 28 palm steps of 0.2 or more, most of them in slides and quick position
changes. Which of those are faults is the user's to say from the films (`~/.cache/riffrind/flicks/hurricane`);
the thresholds, and whether slides and charted shifts need to be told apart, follow from that. Not covered: the
picking hand; other frame rates (the walk is at 60 from the song's start); whether a posture looks natural.
About 20 s a song on this machine; needs a display like the rest of the tool.

**First verdicts (2026-12-03).** The user looked through the first page: most of the listed slides were, slowed
down, a slide to the right fret and then a sudden correction within the fret. Two things came of it.

- *The measure.* Fingertips were measured against the palm, so every quick slide counted (the palm follows the
  finger a few frames behind: out and back, relative to each other, and nothing the eye objects to). They are
  measured where they are on the screen now; the slides fell out of the top of the list, and the same chord
  landing came up many times instead (below). The films show the whole width of the picture (one was cut off).
- *The correction after a slide.* A finger that doesn't press is kept beside the pressing ones (`HandMotion.At`),
  which after a slide put the free fingers over the sliding finger's fret; the view made room for them in that
  fret, moving the pressed fingertip back, and gave the room back when they left for their own notes. A finger
  away from the frets of its own notes (the last and the next) is now marked as passing (`FingerPose.Kept`), and
  a pressing fingertip makes no room for it (`HighwayView.MakesRoom`, the one place the three sharing rules ask).
  Hurricane at 178.2 s: the fingertip arrives at its place and stays (a blip of 0.05 of a fret for one frame is
  left). The counts didn't improve with it: the older sweep is slightly worse on three songs (Hurricane 36 → 41
  starts and stops, 48 → 51 twitches; Wanted Dead or Alive 19 → 27 twitches; Money for Nothing 126 → 134), flicks
  about the same. Out of shape and off-fret stay 0.

Found by the measure and not fixed: the fingers of a chord come down a frame or two after each other, and with
the first one down the others lose their say in where the fingertips meet (`Say`), so the first fingertip shifts
in its fret and back (Hurricane's power chords: the index by about 0.1, flick 0.10-0.13, at every chord). Giving
landing fingers their say early was tried and made Wanted Dead or Alive worse (a finger changing string within a
fret lost its room for two frames); it needs the plan to say which fingers are about to press where.

**Second verdicts (2026-12-03).** Two moments the user called real glitches, and what each was:

- *191.53 s (flick 0.096, the index): a pressed fingertip shifts in its fret for two frames.* The little finger
  lifts, the ring finger isn't down yet, and for those frames the index is the only finger pressing: the others
  lost their say in where the fingertips meet (`Say` counted only pressing fingers while one presses), so the
  index went to where it would stand alone, and back. The same thing as a chord's fingers landing one after the
  other (the open item above). `Say` now counts every finger that is where its own notes have it, pressing or
  not; one only kept beside the hand (`FingerPose.Kept`: moved from its own fret by `HandMotion.At`) keeps the
  old little say. A finger on its way between two frets is `FingerPose.Passing`: it claims no room
  (`MakesRoom`) but keeps its say, so the meeting place moves over smoothly with it. 191.53 s: 0.096 → 0.061;
  the power chord at 140.15 s: 0.133 → 0.088.
- *252.30 s (palm step 0.52): the hand turns back at the 9th fret, then leaps to the 12th.* The thumb's brace for
  the bend at the 14th fret set over the 0.4 s before it, where the hand still was; the turn and the leap were
  two moves. The brace now sets as the hand leaves for the bend's position, not before
  (`HandMotion.Bracing`): the palm is still until the leap. The leap itself stays (the chart gives it 0.12 s).

The four songs with both (before this round → after; out of shape and off-fret 0 throughout):

| | Jerks | Starts and stops | Snaps | Twitches | Flicks ≥ 0.12 | Palm brought up, frames |
|---|---|---|---|---|---|---|
| Hurricane, lead | 1169 → 1123 | 36 → 42 | 97 → 93 | 48 → 40 | 11 → 10 | 252 → 221 |
| Money for Nothing, fingers | 1683 → 1760 | 51 → 31 | 267 → 244 | 126 → 136 | 34 → 24 | 282 → 242 |
| Wanted Dead or Alive (GP) | 476 → 462 | 0 → 0 | 90 → 85 | 19 → 24 | 0 → 0 | 17 → 20 |
| Dust in the Wind, fingers | 105 → 59 | 1 → 0 | 43 → 34 | 12 → 2 | 1 → 0 | 24 → 9 |

Not better everywhere: Hurricane has more starts and stops, Money for Nothing more jerks and twitches, Wanted
Dead or Alive more twitches. The user also saw hops that look like wrong fingerings; which ones wasn't said. The
lint's one candidate among the films is 261.05 s (the 15th fret on the B string under the little finger half a
second after the ring finger bent it there): keeping the ring finger was tried (`Restruck` across one note on
another string) and dropped, it then took the G string's 15th fret too and the sample's lint got worse (tucked
178 → 189).

**The wrist's turn at a bend (asked by the user, 4:20 in Hurricane).** Not a fault: at 260.49 s the ring finger
bends the B string a whole tone at the 15th fret with one finger behind it where the force wants two, so the
thumb hooks fully and the forearm turns as far as it may (`BendTurnMost`), with the string's rise (about 0.1 s),
and back in the 0.1 s before the index plays the 12th fret. It stands out because the bend 0.4 s before it (17th
fret, past the heel: `Grip.High`) is made without the turn. The user: "makes perfect sense"; left as it is.

### A step in the song (2026-12-08)

Reported by the user: the picture lags badly when stepping through a song with the arrow keys (Hurricane). The
cause was the path's window. It is planned through 61 of the palm's places (±0.75 s, 25 ms apart), each a fit of
its own, kept while the song plays on, so a frame of the song playing on works out one or two. After a step none
is known and the frame worked out all 61: 40 to 110 ms on the highway and about 40 ms in the keyboard's view
(Release, this machine; 95 to 300 ms in a Debug build), against 1 to 6 ms playing on and 0.6 ms without hands.
An arrow key held down steps at every key repeat, so every frame was one of those. Wait mode paid the same at
every note it waited for (it steps back to the note), and a stretch that repeats at every round.

- **Over frames** (`PalmPath.Allowance`, the views' `HandsOverFrames`): a frame works out the places the song
  playing on asks for and a few more (4 on the highway, 12 in the keyboard's view for both hands). Until a hand's
  window is whole it is out of the picture (the highway presses the strings from the chart meanwhile, as it does
  without hands), then it comes back over 4 frames: about 0.3 s after a step at 60 frames a second. The worst frame
  after a step is 15 ms on the highway (Hurricane, 43 s) and 7 ms in the keyboard's view (Für Elise).
- **Stills ask for everything at once** (the default of the views; the app's panels turn `HandsOverFrames` on unless
  it takes pictures, as `Gui.Animate` says): the proof's 574 stills and both hand checks are the same.
- **The places are kept across a step** on the highway in a song being played, as the keyboard's view already
  did: they are cleared when the chart or the hand's size changes, not when the time does. A step back to a note
  waited for, or a small step in a stretch that repeats, finds its places: no cost and the hand stays (`--jumps`:
  1 ms after a step of −0.1 s). A still clears them at every jump as before (kept there too, 90 of the proof's
  stills changed: the same chart drawn again with another facing or neck found the places of the look before. In
  the app a look changed while a song plays has always had up to 0.75 s of such places).
- **A clock a hair behind is not a jump** (`PalmPath.Since`): a song that was just set to a time can come back a
  few microseconds before it, which counted as going back.
- Measured by `tools/RiffRind.Shots --song <file> --jumps --at 30,170` (`--only keys` for the keyboard's view;
  `--at-once` the old way, `--no-hands` without).

Not done: not seen in play on Claude's side. A fit still costs 1 to 3.5 ms on the highway, which is what makes
the hand take 0.3 s to come back; a cheaper fit, or the places worked out off the UI's thread, would bring it
back sooner. The catch-up counts ([EST]) were set on one machine.

## The bar (2026-12-07)

The picking hand works the tremolo bar: reached for between strokes (its fist round the bar's end), or held by some
fingers while it plays on (ring and little finger with a pick, the little finger with the fingers), planned in
`Plucking.Bar.cs`; the bar is drawn as the hands are, only around the stretches it is used. `docs/whammy.md` has the
model, the rules and the test songs.


### One-frame spasms in the look screen's demo (2026-12-08; numbers and stills, not seen in play)

Reported by the user from the technique cycle ("quite awful hand flickers", the heavy bend worst). Traced frame by
frame with `Shots --song demo --check --joints --trace` (the demo is a song for the checks now). Five causes, each
fixed where it arose:

- **Heavy bend, 65.6 s and 67.7 s; double-stop bend, 71.7 s** (the whole hand turned 17° and back within three
  frames). The bracing thumb's pull on the palm grew with its distance without end, so for a thumb place out of
  reach the fit had several answers about as good (thumb nearer, fingers millimetres short) and went from one to
  another. The pull is bounded (`ThumbPullMost`), and between two grips the open and the braced fit each go on from
  their own answer of the moment before (`PalmSample.FitBraced`). A rule that let the fingers' reach decide first
  was tried and dropped: with the bound it changed nothing in the demo and added four twitches on Hurricane.
- **Pre-bend, 12.57 s** (fingers leapt 1.5 frets in two frames). A pre-bent note's finger is down 0.42 s ahead of
  the note, the shift was timed to the note. A shift says by when the hand is needed (`HandShift.By`).
- **Barre let go, 8.2 s** (the index flat, then arched two frames later). A finger that lay across strings stands
  up over `Roll`, as it rolls on.
- **Shift into the fingerstyle chord, 50.7 s** (the hand turned 12° one way and 12° the other in ten frames). A free
  finger was held to the edge of the frets the hand has under it: the middle shared the index's fret with the ring
  two frets up, and the palm's fit strained for it (cost 6 → 48) and snapped back. A finger that doesn't press has
  its fret counted from where the hand is as it comes down or lets go (`FingerPose.Frame`) and rides along; the
  clamp to the hand's frets is gone. A waiting finger no longer reaches ahead of a shift: it arrives with the hand.

| | demo, `main` | demo, now | Hurricane, `main` | Hurricane, now |
|---|---|---|---|---|
| twitches | 7 | 0 | 37 | 35 |
| frames where a joint snaps | 21 | 10 | 93 | 86 |
| passages (frames) where a pressing finger can't reach | 4 | 0 | 6 (157) | 3 (3) |
| frames where the bracing thumb misses its place (worst) | 178 | 221 (0.58) | 314 (0.36) | 366 (0.43) |
| jerks | | 93 | 1104 | 1127 |
| off-fret | 0 | 0 | 0 | 0 |

The price: the thumb gives up its place a little more often, and Hurricane has 23 more jerks, all in the plan's
shifts (free fingers go with a hurried hand now; `Takes --fingering --check` lists them as finger jumps at 178.2
and 179.2, where the hand itself goes three frets in two frames). The demo's ten snaps left are fingers coming down
on their strings over `Strike` (35 ms), one way. Open: whether that landing reads as a tick; hurried shifts.

### Fingertips on their nails (2026-12-13; numbers and stills, not seen in play)

The user, at the end of Hurricane's intro (41.4 to 43.4 s: the index holding 12 on the high e, the ring bending 15
on the B): the fingers "flop in" and press with the wrong part of the tip, as if holding with the nails, worst the
index. Measured (`Shots --song <file> --check` now gives each pressing fingertip's last bone against upright,
`HighwayView.HandTipLeans`; `--leans` lists it frame by frame): the index's last bone leaned 72° past upright toward
the hand's edge, its middle joint at 1.82 of its 1.92 radians. The palm's fit asked only that fingers reach their
strings, so it let the knuckles come so near the string next to the palm that the index curled to the end of its
joints, and `HandSolver.Touch` had no room left to arch the tip.

The fit has a term for it now (`FrettingFit`, "On the pad"): each pressing finger that doesn't lie across strings
is bent to its place as it will be drawn, and its last bone leaning past upright toward the hand's edge counts
(`OnPad`, 3 per radian and millimetre of the bone; 1 left the index at 26°, 8 changed little more than 3). The
wanted approach is one function for the fit and the drawn fingers (`Arched`).

| Hurricane's lead | before | now |
|---|---|---|
| fingertip frames on the nail (over 10° past upright) | 1103 (worst 140°, 132 s) | 20 (worst 30°) |
| fingertip frames leaning over 34° along the neck | 177 | 10 |
| the index at 42.0 s (across, along) | −72°, −42° | −5°, −14° |
| frames where the bracing thumb misses its place (worst) | 366 (0.43) | 845 (0.74) |
| jerks / twitches / snaps | 1127 / 35 / 86 | 1134 / 42 / 92 |
| passages where a pressing finger can't reach | 3 | 1 |
| off-fret | 0 | 0 |

The price: the palm sits further past the neck's edge for the fingers to arch, so in bends the thumb reaches its hook
over the neck less often. Open: whether the thumb should win more there (a real hand does both: the thumb hooked
and the fingers on their pads, the wrist turned more); not seen in play.

### What a frame costs (2026-12-13)

The user: Hurricane gets laggy in places, at least in a Debug build. `Shots --song <file> --check` now lists the
slowest seconds (each second's average frame and its worst). On the processor (320 × 180, so nearly all of it is the
hands' layout), all the slowest seconds are bends: 252-253, 128-132, 29-31, 41-42 s. A bend asks for the thumb's
brace, and the palm's fit is then solved for two grips and once between them, each from a relaxed hand and from the
moment before: up to ten solves and 800 evaluations of `FrettingFit` in a frame (two to five, at a few
microseconds each, where no finger presses).

The "On the pad" term above bent each pressing finger a second time per evaluation (`HandSolver.Touch` beside
`HandSolver.Miss`, both from the same unloaded finger). One call gives both now (`Touch(..., out miss, ...)`); the
whole song's `--check` listing is the same to the last digit.

| frame time on the processor | Debug, 252 s | Release, whole song | Release, slowest second (worst frame) |
|---|---|---|---|
| before "On the pad" | 11.4 ms | | |
| with it, as merged | 26.4 ms | 2.45 ms | 11.0 ms (18.2) |
| one call for both | 18.0 ms | 1.62 ms | 6.7 ms (11.0) |

Tried and not kept: ending `Unloaded`'s passes once its joints settle (3.9 passes of 5 on average, 12 % in Debug,
and the hands' numbers move).

On the graphics card (`Shots --song <file> --at 42,252.4 --gpu`, with `--no-hands` for the picture alone; 4×
MSAA, this machine), **the ghost hands are 95 % of the picture's time**:

| | 42.0 s | 252.4 s | without the hands |
|---|---|---|---|
| 1920 × 1080 | 9.18 ms | 6.70 ms | 0.48 ms |
| 3840 × 2160 | 31.38 ms | 22.34 ms | 1.53 ms |

Each hand is a triangle over the whole screen; every pixel inside a sphere round the hand and forearm walks the
distance field up to 64 steps, and every step measures all of the hand's parts (up to 32), then four more for the
normal. Open: measure the parts per step and the steps per pixel, then bound the walk tighter (a sphere per finger
skipped while it is further than the nearest part, a box on screen instead of the whole one) before anything that
changes the picture (a lower resolution).
