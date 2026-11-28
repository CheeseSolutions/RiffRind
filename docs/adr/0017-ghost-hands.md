# ADR 0017: Ghost hands

- Status: accepted (2026-11-28, built with the user stage by stage; merged into `main`).
- Context: the highway shows what to play, not how: which finger, when the hand shifts, which hand taps, how the
  notes are picked. The user asked for translucent hands that play the chart in a plausible, recommended way.
  The history, with what was tried and rejected, is in [ghost-hands.md](../ghost-hands.md).

## Decisions

| Topic | Decision |
|---|---|
| Where it lives | As everything else (ADR 0011): **Game decides, Views draw, Render sees GL.** `Fretbuzz.Game/Hands` plans once per track (`ChartData.Fingering`, `Picking`, `Hands`); the view asks for a pose per frame and only places bones. |
| Fingering | The chart's own fingers and hand positions win where it has them. The rest is a dynamic programme over hand positions, whose candidates are whole holds (the notes struck with the ones still ringing), so chords are held as shapes; a second pass makes the song finger one shape one way (`habits`). |
| Measured, not judged | `tools/Fretbuzz.Takes --fingering <song> --score` plans a chart blind and reports the agreement with its own fingers; `--motion` counts jumps and crossings. A change to the planner is checked against both. |
| Motion | Per finger a list of holds, turned into a pose by rules of playing (prepare, stay planted, leave with the hand, let go when done). Continuous by construction: nothing in a pose or in the drawing switches, everything eases. |
| The picture | The player's own view, translated, not mirrored: seen from the player's side through the neck. The fretting hand's palm and thumb are nearest, its fingers go around the highest string's edge and press toward the viewer; the picking hand is beyond the strings too, its pick pointing at the viewer. Both are drawn over the picture. |
| The look | Procedural, no assets, no dependency: one smooth body per hand (`BodyBatch`, a distance field marched in the fragment shader), bones in millimetres (`HandRig`) with joint limits. Realism of the hand is welcome; scenery is not. |
| The camera | With the hands on, the camera keeps a strip at the bridge's side for the picking hand and looks a little further down for the palm. |
| Setting | `ViewSettings.GhostHands`, on by default, Profiles → Ghost hands. |

## Consequences

- A view with the hands costs about 0.1 ms more per frame here.
- The planner runs twice per track when a chart opens.
- Picking is a pick: fingerstyle, slap and pop wait for a hand that can show them.

## Amendment (2026-11-28): the hands follow the facing

"No direction setting" held for the hands alone. With `ViewSettings.Facing` the whole neck has one: facing away is the
view described above; facing the player everything off the strings' plane is mirrored in depth, the hands with it.
The fingertips' layout runs before the strings are drawn, so pressed strings can follow them (`docs/look-settings.md`).
