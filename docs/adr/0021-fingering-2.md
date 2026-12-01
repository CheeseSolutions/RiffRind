# ADR 0021: Fingering 2, both hands planned from what is known

- Status: accepted (2026-12-01, planned with the user), built on `fingering-2`. Research, sources and the
  figures before: [fingering.md](../fingering.md). Replaces the planner and motion of
  [ADR 0017](0017-ghost-hands.md); builds on the hand of [ADR 0020](0020-anatomical-hand.md).
- Context: the fingering planner was a dynamic programme with some sixty hand-tuned costs that looked one note
  back, measured spans in frets, knew a "habit" only for chords, and left the hand's motion to decide lingering,
  bend helpers and shifts again by itself. The picking hand alternated on the grid without looking at the stroke
  before, knew no fingers, and was a fixed posture. The user asked to throw out what was established and rebuild both
  on research.

## Decisions

| Topic | Decision |
|---|---|
| Greenfield | The old planner and motion are measured first (fingering.md, section 1) and then replaced outright; only the figures are kept. An exception to "new models go in beside the classic one" (code-quality §7), by the user's decision. |
| Measures | `FingeringReport` (Charts): agreement with the chart's fingers by kind of note, agreement with a finger per fret from the chart's hand position (most single notes carry no finger), shifts and how they are made, finger travel, hops, repeated figures fingered alike, technique violations. A fixed sample (`tools/fingering-sample.txt`). |
| One state | The fretting hand's state is which finger is down where, the index finger's fret and the grip. The plan is a path of states over the chart's events; costs are between states (which fingers move, how far in millimetres, in how much time), not between notes. |
| Reach | In millimetres on a real neck for every pair of fingers, comfortable and most, from the profile's hand size. "Four frets anywhere" goes. |
| Style | `FingeringStyle`: named weight sets, `Rock` (default) and `Classical`; a profile setting. |
| Intents | The plan says what the hand does with it: guide fingers through shifts, fingers kept and planted, bend supporters, barres and their kind, the landing order in a chord, the grip. The motion carries intents out and decides nothing about fingering; the view draws. |
| Grips | Thumb behind, over the top, barre, high position: weights the hand eases between, decided in the plan ahead of the passage. |
| The picking hand | One model for a pick and for fingers: an attack (which strings, with what, how) and the hand's state around it (anchor, palm). The mode (pick, fingers, hybrid; bass: fingers, pick, slap) is the chart's, the profile's, or guessed per section. Fingers are assigned by a small path search like the fretting hand's. |
| Data | `GuitarNote.Pluck` (p, i, m, a, c); Guitar Pro's right-hand fingers, brush durations and the track's instrument are imported, Rocksmith's down strokes too. The chart's own marks win. |
| Sources | Every constant names its source or is marked an estimate. |

## Consequences

- Fingerings change everywhere a chart gives none (Guitar Pro, single notes of Rocksmith charts, lessons); the
  figures of section 1 are the comparison, and the user reads listings and plays after the planner, the view and the
  picking hand are each done.
- `HandReach.Frets`, `FingeringPlanner*`, `Habits`, `HeldShapes`, `Picking`, `PickEvent`/`PickPose` go; their tests
  are rewritten as tests of the rules in fingering.md.

## Deviations (as built, 2026-12-01)

- The picking hand's place is a posture per mode (pick, fingers) the hand eases between, not a least-squares fit of
  its own with anchor contacts. What the posture shows is the plan's since the second round (hybrid fingers, who
  braces, the bass thumb's anchor, the tapping finger, slap and pop, force, pinch): fingering.md, section 9.
- The first round carried Hands 4's techniques over where the plan said to rebuild them; the second round's table
  in fingering.md, section 9, says what is rebuilt and what is still carried over.
- Guitar Pro's brush durations and rasgueado and Rocksmith's strum directions are not imported; the synth strums by
  the chart's marks, not the planned strokes.
- Stroke and plucking-finger marks are on the highway, not in the tab.
- The style and the picking hand's choice are rows of the Look screen (with the hand's size), not of Profiles.
- `capture.sh`/`compare.sh` of cleanup 4 were not rerun: fingerings changed by design, so its fingering listing and
  stills no longer compare.
- Fourth round (fingering.md, section 13): single notes are fingered from the hand's frame, not weighed finger by
  finger ("costs between states" stays for chords and for the path between frames); the palm's place in the view is
  a function of the song's time, no longer a filter over frames.
- A chart's fingers and hand shapes win over the plan's own wherever the chart gives them (user's decision,
  2026-12-01, after comparing Wanted Dead or Alive as a Rocksmith and as a Guitar Pro file: the plan alone read
  better there). A setting to prefer the plan is for later. The one exception stays: two strings bent together
  take a finger each whatever one finger the chart writes.
