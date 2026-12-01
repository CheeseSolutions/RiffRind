# ADR 0022: String forces under both hands

- Status: accepted (2026-12-01, planned with the user), built on `string-forces`. Research, model and figures:
  [string-forces.md](../string-forces.md). Builds on [ADR 0020](0020-anatomical-hand.md) and
  [ADR 0021](0021-fingering-2.md).
- Context: the ghost hands were geometry. A bend turned the hand the same on every string, the thumb hooked over
  the neck for every bend, helpers were a fixed two, the planner's bend costs were per semitone, and a pick never
  moved its string. The user asked for the strings' forces to be expressed on both hands.

## Decisions

| Topic | Decision |
|---|---|
| One model, in newtons | `Music.Guitar.StringSet` (gauges and materials, published unit weights), `StringForces` (tension, bend force and travel, press force, pluck force) and `HandStrength` (what fingers press and hold sideways with, helpers, the hooked thumb, effort). Every constant is sourced or marked an estimate. |
| The force decides the plan | User's decision: the bending finger, its helpers and the thumb's grip come from the effort, not from fixed rules. Agreement figures were re-measured. |
| A string set per gear | User's decision: `GuitarSetup.Strings` (Gear, Neck on the highway, "Strings"); tension from gauge, tuning and the gear's scale length. Handed down like the scale length: `PlayedBy.GuitarStrings` to `GuitarChart.Forces`. |
| Replace, no switch | User's decision, as for Fingering 2: an exception to "new models go in beside the classic one". |
| Layers | Music holds the physics, Charts decides who carries what (`HandLoad`, intents, the pose's loads and brace), Views draw. The view computes no force. |
| The thumb can hold | The bracing thumb is a term of the palm's least-squares fit, weighted by the plan's brace per bend. |
| The picking hand | An attack has a relative force and the newtons its strings push back with; the struck string is pushed aside before it is let go, and the ring is as wide as the stroke was hard. |
| The drawn bend | Unchanged: `BendLift` per semitone, the user's checked look. The model's travel (different per string) is in the doc for a later decision. |

## Consequences

- Fingerings change at bends near the nut; helpers and the thumb's grip change at every bend. The sample's agreement
  is unchanged (83.17 %).
- A gear's string set, tuning and scale length change what the hands do: lighter strings, fewer helpers.
- `machine.json` gains a field; an older file reads as the usual set.

## Deviations from the plan

Listed in string-forces.md, section 7: no fulcrum residual (the old wrist turn is scaled by the hook instead), the
style's bend preferences and two bend costs kept beside the effort, and most of the picking hand's load (anchors,
the pick giving, slap and pop) not built. Checked in stills and by measurement only.
