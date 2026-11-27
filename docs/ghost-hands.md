# Ghost hands

Asked for by the user (2026-11-27): translucent hands on the highway that show a plausible, recommended way to
play the chart: which finger frets which note, when the hand shifts, how the fingers prepare, which hand taps, how
the notes are picked. For beginners and intermediate players; for left- and right-handed players. Always on for now
(`ViewSettings.GhostHands`, no setting on a screen yet). Branch `ghost-hands`.

Decided with the user: **stylized hands built in code** (rounded segments, no art assets, no dependencies) and a
**picking hand that floats at the bridge-side edge of the picture** (the real bridge is rarely in the picture) and
comes onto the frets for taps.

## How it is built

```
Songs (model)  →  Game/Hands (plan, built once in ChartData)  →  Views (pose per frame)  →  Render (CapsuleBatch)
```

- **Fingering** (`Fretbuzz.Game/Hands`, stage G2): a finger and a hand per note and the hand's positions over
  time. The chart's own data wins where it has any (`Note.Finger`, `ChordShape.Fingers`, `HandPosition`,
  `ShapeSpans`); the rest is worked out by dynamic programming over hand positions (stretch, shifts against the time
  available, hammer-on chains, slides keep their finger, bends prefer the ring finger).
- **Motion** (stage G3): keyframes per finger: press, lift, travel at a realistic speed, arrival a moment before the
  note, free fingers hovering over their fret; fading out in long rests.
- **Picking** (stage G4): strokes from the chart where it has them (the importers drop pick direction, picking finger
  and which hand taps today), else from rules (down on the beat, alternate by subdivision).
- **Pose** (`HandRig`, Views): a finger is three bones in one plane; its two outer joints bend together, so the
  knuckle and the tip decide the whole finger. Bones are an average adult hand's in millimetres, scaled by the
  highway's string gap (a real neck's 7 mm at the nut).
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

**Fifth try (2026-11-27), after the user's photo of their own fretting hand seen from above:** the hand was the
wrong way round in depth. The fourth try had the wrist toward the player and the fingers on the strings' far side,
pads showing; the bright pad marks read as nails on the wrong side. Now, as in the photo:

- **The palm is behind the neck** (into the picture) and faces it; the neck's highest-string edge rests where the
  fingers begin, so the finger bases are close together at that edge.
- **The fingers come around the edge to the front** and press the strings into the picture: their backs and nails
  show. A nail lies on the back of the bent fingertip (worked out from the bend, not from a fixed side).
- **The thumb lies on the neck's back** and shows past the lowest string's edge, seen through the neck.
- The hand drops away from the edge when a pressed string is closer than a curled finger gets.
- Less extra room under the strings is needed (`HandRoom` 0.8, `HandBoard` 0.4), so the highway's far end is back
  under the heading's line.

The description below is the fourth try's where it speaks of pads and the far side.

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

`Fretbuzz.Game/Hands`: `FingeringPlanner.Plan` → `ChartData.Fingering` (a finger per note, which notes the picking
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

**Measured** with `tools/Fretbuzz.Takes --fingering <song> --score`, which fingers every part without the chart's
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

## Stages

| Stage | What | State |
|---|---|---|
| G1 | Look: smooth body, rig, static poses, direction setting | perspective accepted; palm room and picking hand open |
| G2 | Fingering planner, `--fingering` dump and agreement score, finger digits in the tab | done |
| G3 | Fretting hand in motion | |
| G4 | Picking hand: model fields, importers, strokes | |
| G5 | Tapping, harmonics, thumb, 7–8 strings, wait mode | |
