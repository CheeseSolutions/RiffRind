# ADR 0024: Keyboard hands

- Status: accepted (2026-12-03, planned with the user), built on `keyboard-hands`. Research, model, figures and what
  was not built: [keyboard-hands.md](../keyboard-hands.md). Builds on [ADR 0019](0019-instruments.md) (instruments),
  [ADR 0020](0020-anatomical-hand.md) (the hand), [ADR 0021](0021-fingering-2.md) (the guitar's plan),
  [ADR 0023](0023-note-sources.md) (the keyboard).
- Context: the keyboard drew keys and bars; no finger on a note, no hands. The user asked for a fingering worked
  out for any piece and ghost hands that play it, built on the hand the guitar's hands use.

## Decisions

1. **Lift, don't generalize** (user's choice). What is the same method on both instruments moved out of the
   guitar's code first, with the guitar proven unchanged: the hand's size (`Music.HandSize`, `Profile.Hand`), move
   timing (`Charts.Hands.HandTiming`), the wrist against an elbow (`Body.Arm`), a placed hand
   (`Views.Body.HandPlacement`), the palm's planned path (`Views.Body.PalmPath`), a probe for the tools
   (`IHandProbe`, `HandCheck`, `Flicks`). The guitar's planner, its hold-to-pose machine, lint and report stay the
   guitar's; the keyboard has its own. A merge of the two is not planned: they share no rule.
2. **The plan reads pitches.** `KeyHands.Of(chart)` hangs beside any chart, so a guitar part played on keys has
   hands. No `KeyboardChart`.
3. **Published rules as named costs.** The fingering is the cheapest path under Parncutt et al.'s (1997) points,
   extended to chords, held and repeated notes, rests and the pedal by estimates that are marked as such. Written
   hands and fingers win (as a chart's fingers win on the guitar).
4. **The model carries fingers and the pedal.** `KeyboardNote.Finger`, `KeyboardPart.Pedal`; piano staves import
   from MusicXML and Guitar Pro through alphaTab with their written fingers; MIDI keeps controller 64.
5. **Millimetres on a real keyboard** are the seam between the plan and the view (`KeyLayout`, `KeyReach`,
   `KeyTouch` in `Music.Keyboard`; `KeyHandPose`). The view draws its keys in those proportions.
6. **The view's hands are the guitar's hand**: `RiffRind.Body` unchanged, a least-squares fit of the palm
   (`KeyFit`), the shared path, `HandBody` for the skin.
7. **The PIG dataset is not downloaded**: its page allows academic use only and asks for a registration. The plan
   is measured against fingered public-domain scores instead.

## Amends

- ADR 0019: "no abstract hand" stands for the plans; the hand's size and the timing of a move are now shared types.
- ADR 0020's deviations: the wrist's range is a term of both instruments' fits through `Body.Arm`.

## Consequences

- Profiles keep their hand size at the profile's level (an older profile's guitar hand size is back at medium).
- The keyboard's stills changed (key proportions, hands, finger numbers).
- Open: [keyboard-hands.md](../keyboard-hands.md), section 7.
