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

**Third try (waits for the user):**

- **The hand holds the neck as on a guitar.** The wrist lies past the highest string's edge and behind the strings,
  the palm faces the neck's back, the fingers come around that edge toward the player and curl back onto the
  strings. With the low string on top that edge is the bottom of the strings: the palm is under the board, hidden
  by it as a neck hides it, and only the fingers show. With the low string at the bottom the hand comes over the
  top and its palm lies over the near end of the highway (fading out).
- **No direction setting**: the string order decides. Profiles → Ghost hands switches them on and off.
- **Fingers bend only as a real hand's can** (`HandRig.Flex`): sideways at the knuckle by at most 24°, at the
  knuckle between 17° back and a right angle toward the palm, the two outer joints together and toward the palm
  only. A tip no such finger reaches is missed, not forced; the hand comes further around the neck until its
  furthest fingertip is in reach.
- **Real size again** (the fingers are 85 % as thick): with the palm hidden, the hand no longer fills the picture.
  The hand is a quarter wider than a real one, as the highway's frets are for its string gap.
- No thumb: it is behind the neck.
- A pad in the string's colour marks where each finger presses, seen through the hand; the pick likewise.

Known rough: the picking hand is a fist at the picture's edge, its thumb not yet bound by the joint limits; the
fingers come up through the board in front of the strings (the highway's board lies where a neck has none); a
chord's gems at the now line hide the pads under them; a barre is one fingertip on its furthest string; the hand
doesn't turn toward the frets it stretches for.

Cost: each hand is a pass over the pixels inside its bounding sphere (up to 64 steps of about 20 segments); not
measured yet, to be measured in G3 with both hands moving and two seats.

## Stages

| Stage | What | State |
|---|---|---|
| G1 | Look: smooth body, rig, static poses, direction setting | third try, waits for the user |
| G2 | Fingering planner, `--fingering` dump and agreement score, finger digits in the tab | |
| G3 | Fretting hand in motion | |
| G4 | Picking hand: model fields, importers, strokes | |
| G5 | Tapping, harmonics, thumb, 7–8 strings, wait mode | |
