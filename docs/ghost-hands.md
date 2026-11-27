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
- **Drawing** (`CapsuleBatch`, Render): rounded segments with a radius and a colour per end, instanced. The batch
  writes its depth first and then its colour, so overlapping fingers read as one translucent body instead of
  darkening where they cross; outlines are more opaque than faces (a rim).

## Stage G1: the look (2026-11-27, waits for the user's verdict)

What is there: `CapsuleBatch`, `HandRig`, `HighwayView.Hands.cs`. The fretting hand takes the pose of the notes
being played from the chart's own fingers and hand positions (a finger without one is guessed from the hand
position) and eases between poses; the picking hand only follows the string. No planning yet: timing, preparations
and strokes are G2–G4.

Choices made while looking at screenshots, for the user to accept or redirect:

- **The fretting hand comes into the picture from below, whichever string is on top.** On a guitar the fingers come
  over the highest string's edge. From above the strings they lay over the notes coming down the highway; from the
  player's side nothing of the hand is over the highway, and without a thumb in the picture the two look the same.
- **Fingers are nearly straight.** The camera looks down at the strings: a strongly bent finger hides its own tip.
- **A pad in the string's colour marks where each finger presses**, drawn before the hand so it shows through it;
  the pick likewise.
- **Fingers are 60 % as thick as real ones** and the picking hand 75 % the size of the fretting hand.
- Only the fingers and the beginning of the palm are drawn (the palm is under the neck on a guitar); no thumb yet.

Known rough: the picking hand is a clump more than a hand; a chord's gems at the now line hide the pads under
them; a barre is one fingertip on its furthest string.

Cost: one more instanced draw of about 30 segments; the draw time went from about 2.4 to about 3.0 ms in a debug
build over one short run (noisy, to be measured properly in G3).

## Stages

| Stage | What | State |
|---|---|---|
| G1 | Look: capsule batch, rig, static poses | done, waits for the user |
| G2 | Fingering planner, `--fingering` dump and agreement score, finger digits in the tab | |
| G3 | Fretting hand in motion | |
| G4 | Picking hand: model fields, importers, strokes | |
| G5 | Tapping, harmonics, thumb, 7–8 strings, wait mode | |
