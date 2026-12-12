# Hand anatomy: what the ghost hands' rig is built on

Research for Hands 4 (2026-11-30, asked for by the user: a joint model realistic enough to serve every future
instrument). The model is in `src/RiffRind.Views/Body` (`HandAnatomy`, `HandSolver`, `HandBody`); the decisions are in
[ADR 0020](adr/0020-anatomical-hand.md); how the guitar's hands use it is in [ghost-hands.md](ghost-hands.md).

**How far to trust the numbers.** Several primary tables were behind paywalls. What is marked **[EST]** is an estimate
anchored on what could be read (abstracts, figures, secondary citations) and then tuned by eye against the study
stills (`tools/RiffRind.Shots --only anatomy`). Everything else is the source's own figure.

## Bones

Lengths joint to joint, millimetres, from X-rays (Buryanov & Kotiuk 2010, *Proportions of hand
segments*, Int. J. Morphol.). These are `HandAnatomy.Average`:

| Digit | Metacarpal | Proximal | Middle | Distal |
|---|---|---|---|---|
| Thumb | 46.2 | 31.6 | – | 21.7 |
| Index | 68.1 | 39.8 | 22.4 | 15.8 |
| Middle | 64.6 | 44.6 | 26.3 | 17.4 |
| Ring | 58.0 | 41.4 | 25.7 | 17.3 |
| Little | 53.7 | 32.7 | 18.1 | 16.0 |

- The fingertip's pad adds 3.7 to 5.7 mm past the bone (same source); the rig's distal bones end at the bone, the
  drawn tip's radius is the pad.
- A hand of another size is the table scaled (`HandAnatomy(size)`). The profile's hand size scales it by the index to
  little finger stretch the fingering rule already uses (`HandReach.Stretch`: 100 / 112 / 126 mm).
- Radii at the joints (`AtKnuckle` to `AtTip`) are **[EST]**: finger breadths of about 16 to 20 mm at the first
  joint, tapering to 11 to 14 mm at the tip, a finger about 1.12 times as broad as deep (`Broader`). First drawn at
  those, then slimmed about 8 % by eye: a translucent body reads thicker than skin.
- Where the knuckles sit on the palm (`KnucklesAt`), the metacarpal arch and the bases at the wrist are **[EST]**
  from the metacarpal lengths and a palm about 84 mm broad.
- The web between two fingers starts about a third of the way along the first bone (11 to 14 mm past the knuckle's
  centre): `HandBody.WebReach` 0.32.

## Joints and their ranges

Names and order are OpenXR's 26 hand joints (palm, wrist, four per thumb, five per finger), so recorded hand data
could drive the rig later. Angles are the model; positions come from one function (`HandAnatomy.Place`).

| Joint | Model | Range (radians in code) | Source |
|---|---|---|---|
| Finger knuckle (MCP), bend | `FingerAngles.Knuckle` | −0.3 to 1.6 (−17° to 92°) | Lin, Wu & Huang 2000: 0 to 90°; active hyperextension 15 to 30° |
| Finger knuckle, sideways | `Spread` | ±0.24 to ±0.42 by finger, shrinking as the knuckle bends | Lin et al.: ±15°; the shrink (cos^0.7 of the bend) is **[EST]**: the collateral ligaments tighten in flexion |
| Middle joint (PIP) | `Middle` | 0 to 1.92 (110°) | Lin et al. |
| End joint (DIP) | `End` | −0.17 to 1.57; to −0.52 lying flat | Lin et al.: 0 to 90°; hyperextension under load **[EST]** |
| End joint, unloaded | `EndShare` | 0.67 × the middle joint | Lin et al. (DIP = ⅔ PIP) |
| Ring and little metacarpals (CMC IV, V) | `HandPosture.Cup` | up to 0.21 and 0.44 (12°, 25°) | **[EST]**: the fourth and fifth metacarpals are known to flex at their bases (the palm cups), the fifth about twice the fourth; no table was read |
| Thumb base (CMC), two axes | `ThumbAngles.Radial`, `Palmar` | −0.35 to 1.05, 0 to 0.87 | Hollister et al. 1992 (a saddle: two skew axes, neither along the bones); ranges **[EST]** |
| Thumb knuckle, end joint | `Knuckle`, `End` | −0.1 to 1.05, −0.26 to 1.4 | **[EST]** from commonly quoted clinical ranges (knuckle about 0 to 60°, end joint about −15° to 80°) |

- **Fingers converge.** Bent, every fingertip points at the scaphoid (the base of the thumb); extended, they fan.
  The rig turns each finger's bending plane (`Fan`, `Converge`: up to 0.14 and 0.26 rad at the little finger, **[EST]**).
  `HandSolver.Touch` allows for it: the first version did not, and a real song had 52 passages with a finger out of
  shape instead of 21.
- **A loaded fingertip.** The ⅔ rule holds for a free finger only. A pressing finger's end joint goes wherever the
  load puts it: arched onto its tip, or flat (hyperextended) across strings. `Touch` takes the direction the last bone
  should press along and how flat it lies, and turns the bone toward that as far as the other joints' ranges allow.
- **Wrist and forearm** (flexion and extension about 70° and 65°, deviation about 20° radial and 35° ulnar **[EST]**,
  an elliptical limit; pronation about the line from the radial head to the ulna's head): the fretting hand's
  placement keeps the wrist inside those ranges against a forearm that comes from an elbow point (each range by
  itself, no ellipse). There are no wrist angles in `HandPosture` and no pronation yet.

## Fingers are not independent

- ElKoura & Singh 2003 (*Handrix: Animating the Human Hand*, a guitar's fretting hand): the free fingers take the
  posture that goes with the constrained ones, learned from recorded hands.
- Häger-Ross & Schieber 2000 (*Quantifying the independence of human finger movements*): the thumb and index are
  the most independent, the ring finger the least, then middle and little.
- Neighbouring knuckles cannot bend far apart: about 25° to 35° between two fingers **[EST]** from Lin et al.'s
  inequality constraints.

In the rig: `HandAnatomy.Dependence` (index 0.25, middle 0.45, ring 0.6, little 0.5: the share of its neighbours'
bend a free finger takes, the nearest counting most) and `KnuckleApart` (0.52, 0.44, 0.52 rad). `HandSolver.Follow`
is a pure function of the other fingers' angles.

## Movement

- **Reaches are smooth and bell-shaped**: minimum jerk (Flash & Hogan 1985), the curve `Easing.Smoother` already is
  (6t⁵ − 15t⁴ + 10t³). Longer for further.
- **Fretting fingers land before the note**: 35 to 65 ms ahead of the pluck (Heijink & Meulenbroek 2002, *On the
  complexity of classical guitar playing*). `HandMotion.Strike` is 35 ms.
- **Release, don't lift**: idle fingers of trained players stay 5 to 13 mm over their fret **[EST]** (teaching
  literature and video, no measured table found). Free fingers hover about 10 mm, idle ones about 17 mm.
- **Holding a rod** (the tremolo arm): the rod lies in the crook of curled fingers, across the first bone's pad, not
  at the fingertips. `HandSolver.Wrap` closes a finger round a rod: each bone in turn, from the knuckle, bends from
  open until its pad's side lies on the rod, within the joint's range; `HandSolver.Gap` measures surface to surface.
  It needs the finger to cross the rod (tested up to 50° from square) and the rod near the crook (`docs/whammy.md`).
- **Hammer-on**: the finger falls from the knuckle, accelerating into the string, from 10 to 15 mm **[EST]**.
- **Pull-off**: the tip pulls the string sideways toward the floor and lets it snap off, by curling; it is a pluck.

## The neck's back and the thumb

- Thickness board to back: 20 to 22 mm at the 1st fret, 22 to 25 mm at the 12th (makers' published specs).
- Back profiles as a superellipse |y/a|ⁿ + |z/t|ⁿ = 1: C n ≈ 2, D 2.5 to 3, U 3 to 4, V about 1.5 **[EST]** (fitted
  by eye to makers' profile drawings). `NeckProfile`, `NeckGeometry.Back`/`Within`.
- The thumb's pad rests on the back between index and middle finger, past the middle of the back; behind the middle
  for a barre (the hand squeezes); hooked over the top edge for bends and wide vibrato (the grip the push works
  against).

## Drawing a hand as a distance field

- Exact round cone between two spheres (Inigo Quilez, *distance functions*, `sdRoundCone`); a rounded triangle slab
  for the palm (`udTriangle` minus a radius).
- A finger blends smoothly with its own bones and with the palm, and only by hard minimum with other fingers: with
  one blend distance for everything, fingers side by side fuse into a mitten.
- Fingers are broader than deep, narrower between the joints than at them (`waist`), with a web between neighbours,
  the ball of the thumb and the heel as pads on the palm.

## Sources

- Buryanov A., Kotiuk V. (2010). Proportions of hand segments. *Int. J. Morphol.* 28(3).
- Lin J., Wu Y., Huang T. S. (2000). Modeling the constraints of human hand motion. *Workshop on Human Motion*.
- Hollister A. et al. (1992). The axes of rotation of the thumb carpometacarpal joint. *J. Orthop. Res.* 10(3).
- ElKoura G., Singh K. (2003). Handrix: animating the human hand. *Symposium on Computer Animation*.
- Häger-Ross C., Schieber M. H. (2000). Quantifying the independence of human finger movements. *J. Neurosci.* 20(22).
- Flash T., Hogan N. (1985). The coordination of arm movements. *J. Neurosci.* 5(7).
- Heijink H., Meulenbroek R. G. J. (2002). On the complexity of classical guitar playing. *J. Motor Behavior* 34(4).
- Khronos OpenXR, `XR_EXT_hand_tracking` (joint names and order).
- Quilez I., *Distance functions* (iquilezles.org).
