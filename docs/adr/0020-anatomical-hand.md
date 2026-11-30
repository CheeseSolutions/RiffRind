# ADR 0020: An anatomical hand

- Status: accepted (2026-11-30, planned with the user, built on `hands-4`). Research and sources:
  [hand-anatomy.md](../hand-anatomy.md). Amends [ADR 0017](0017-ghost-hands.md) (the look and the pose).
- Context: the ghost hands read wrong in three ways (user): free fingers were spastic, hammer-ons and pull-offs
  unnatural, and the widened palm made the fingers look like bones sticking out. The rig was three bones per finger
  in one plane, positions only, in `Views/Guitar`; the neck had no back; frets were 1.6 to 1.9 times a real neck's
  against the string gap, and the hand was stretched over them by moving segment ends under fixed radii.

## Decisions

| Topic | Decision |
|---|---|
| Where the hand lives | `Fretbuzz.Views/Body`, free of any instrument: `HandAnatomy` (data and forward kinematics), `HandSolver` (what a finger can be asked), `HandBody` (the skin), `HandStudy` (a hand alone, for stills). A guitar's hands are postures on it; a keyboard's will be too. |
| The model is angles | A `HandPosture` (per finger: sideways, knuckle, middle, end; the thumb's saddle joint as two angles, knuckle, end; the palm's cup). Positions come from `HandAnatomy.Place` only, in OpenXR's joint order. Every solver ends inside the joints' ranges. |
| Three things a finger is asked | `Touch` (tip at a point; pressing, its last bone turns toward the load, arched or flat), `Follow` (no place to be: it goes along with its neighbours), `Oppose` (the thumb's pad to a point, damped least squares from rest). |
| Fret spacing is the neck's data | `NeckShape.ScaleLengthMm` + `FretWidening` (0: a real neck's, 1: the classic wide highway, the default until the user decides). `FretScale` is an instance on `NeckGeometry`. On a real neck nothing is stretched. |
| Over widened frets | The hand is life-size and the whole body is stretched along the neck in the shader (`BodyBatch.Stretch`), the fingers' breadth spared 60 % of it (`StretchedFingers`). Segment ends are no longer moved under fixed radii. |
| The neck has a back | `NeckProfile` (C, D, U, V: a superellipse), thicker at the 12th fret, `NeckGeometry.Back`/`Within`. Not drawn. The thumb's pad rests on it, behind the middle for a barre, hooked over the edge for a bend. |
| The body | Exact round cones with elliptical sections and a waist, slabs for the palm, groups: a finger melts into the palm and only touches other fingers. One `HandBody.Emit` for every hand. |
| Free fingers | In the chart's motion a finger with time to spare waits low over the place it left and goes calmly. In the view its bend is mostly `Follow`'s where that clears the strings, and a finger that doesn't press follows 80 ms late. A pressing finger is exact: the note is where its tip is. |
| Arrivals and leaves | Hammer-ons and taps cock and fall (`FingerPose.Raised`), pull-offs drag the string before the note and follow through (`Flick` from before the release, `Drag`). |
| Measured | `tools/Fretbuzz.Shots --song --check` also reports the free fingers (way a second, turns a second, fastest); `--only anatomy` draws the hand alone in eight postures from five sides. |

## Deviations from the plan

- The fretting hand's placement is still the ordered passes it was (reach, cramped, barre turn, short of the string),
  ported to the new rig, not one solve over named terms. `NeckGeometry.Within` exists and is tested but the palm is
  not yet kept out of the neck by it (`KnucklesPast`/`KnucklesNear` still do that).
- No wrist joint, wrist limits or elbow: the forearm runs from the wrist toward a point.
- Arrivals and leaves are fields on `FingerPose` (`Lift`, `Raised`, `Flick` + `Drag`), not one kind with a phase.
- The back's profile has no row on the Look screen (it is not drawn; presets carry theirs, a custom neck is a C).
- Nails are a brighter patch, not shape.

## Consequences

- `HandRig`, `HandFrame` and `BodyBatch.StretchX` are gone. Stills with hands all changed; stills without are
  pixel-identical, fingering, theory, synth and effects byte-identical.
- The pose dump (`Takes --dump`) has two more columns per finger (`Drag`, `Raised`).
