# The tremolo bar (whammy) (2026-12-07, branch `whammy`)

Asked for by the user: "for the ones that include it [...] showing it in all the views and [...] with the ghost
hands. The picking hand needs to realize if it has time to reach for the bar and just whammy on ringing notes or it
actually needs to grab onto it with a few fingers and use it during picking [...] for both finger and pick plucking."

`Technique.Tremolo` is tremolo *picking*. The bar is called the bar (or whammy) everywhere, to keep the two apart.

## Where it comes from

Guitar Pro (through alphaTab: `Beat.WhammyBarPoints`, offset 0–60 across the beat, quarter tones), MusicXML and
alphaTex (`{tb (0 -4 0)}`, quarter tones). Rocksmith charts have no bar; RB3 and MIDI have none. **GP3 files carry
none either**: alphaTab 1.9 reads their bends and drops their tremolo bar (checked with a probe on three GP3 files that
have it; the bytes are there). GP4 and later are fine.

## The model: one curve per part

`GuitarPart.Bar` (`Songs/Guitar/GuitarBar.cs`). The bar moves the bridge, so it bends every string that rings, open
strings too: it is the part's, not a note's, and not a bend (a bend is one string pushed; every `MaxBend > 0` rule,
string pushes, helper fingers, bend metering, would take it for one).

- The importer hands over each beat's written curve; `GuitarBar` joins them once: a curve that starts where the last
  ended goes on from it, or **snaps** over 40 ms where the value jumps (Eruption's held dives, each beat starting again
  from rest: the bar let go at the next pick); one that ends away from rest **comes back** over 0.1 s; one that starts
  away from rest is a **pre-dive**, pushed 0.12 s before its note. [EST: by ear and eye.]
- `At(t)` eases between points (smoothstep, as bends do); `Along` is the one easing rule for any copy of the curve.
- `Uses`: from rest to rest, each with its shape read from the points (dip, dive, pull, pre-dive, vibrato), never from
  the file's own word for it (Guitar Pro 4's type byte often contradicts its points).
- `GuitarPart.OffsetAt(note, t)` is the one pitch rule of a guitar note: bend, slide, vibrato and bar. `AttackPitch`
  hears a pre-dive (the note struck down); `SoundingPitch` is the pitch before bends and the bar (a harmonic's node).
  `PartNote.Bar` carries the curve over each note to what only hears notes (judging).

## Seen, heard, judged

- **Synth**: every note follows `OffsetAt`; the open strings ringing along follow the bar too.
- **Highway**: a tail the bar moves goes down with a dive (up when pulled), less and less per semitone (half of
  0.4 at 3.3 semitones: an octave's dive mustn't sink a tail through the strings below), in the bar's lavender as far
  as it moves it. The strings themselves don't move (the bar doesn't push them sideways). Each use has a mark on the
  note it moves first (its shape drawn small and how far, in steps: -½, -1, -6, +2). A pre-dived gem flies in low.
- **Tab**: "w/bar" and a line over the staff that follows the bar, with its depth at its deepest. `Shots --tab` draws
  tab stills.
- **Judging** (`DetectionPlan`): an attack may sound anywhere the bar goes in its first 0.1 s (and a pre-dive may be
  struck before the bar is down); a note the bar moves is checked where the bar arrives and stays at least 60 ms
  (`HoldKind.Bar`, the same arrival rule as bends); a sustain is checked only where the bar is steady, at its pitch
  there.
- **Learn**: `SongFacts` counts uses (`Count.Bar`, index version 8); P10.4 links to songs with two or more, and its
  examples and a new Watch step use the real bar (they were bends down before).

## The hand on the bar

`Plucking.Bar.cs` plans, per stretch of uses (uses less than 0.8 s apart are one: the hand doesn't let go between
them), how the picking hand works it, by the times of its attacks and the one move rule (`HandTiming.Move`):

| Grip | When | Pick | Fingers |
|---|---|---|---|
| Reach | no attack while the bar moves, and 0.14 s at least to get there after the last stroke and back before the next | the hand leaves the strings, its fist round the bar's end, the pick kept between thumb and index | the same fist |
| Hold | an attack while the bar moves, or no time to get there and back | ring and little finger round the bar, the pick plays on (Van Halen) | the little finger round the bar, thumb, index, middle and ring pluck on (Jeff Beck) |

`PluckPose.Bar` (the fist), `BarHold` (fingers on it while playing), `BarPush` (where the hand has it, semitones) and
`BarShown` (the bar's presence). The bar is drawn as a real arm is built (`HighwayView.Hands.Bar.cs`; first drawn as a
stick out of the bridge, which the user called "a stick conveniently sticking up"): screwed into the body behind the
saddles and the bridge plate (about 110 mm behind the picking spot), past the highest string; a short riser out of the
body (24 mm), then a long arm (115 mm, a 30 mm tip) lying over the body a little off it, along the strings toward the neck (turned 0.2 rad
toward the low strings at rest; a second round, after the user saw it held upright and sent a photograph of a player:
it lies along the strings, tucked under the ring and little finger). It turns in its socket and tilts in toward the body
for a dive (out for a rise; 0.22 rad for a whole dive, half of it at 4 semitones). Reached for, the fist closes on the
tip at the arm's resting turn, palm toward the body, and pushes it in; held while the hand plays, the arm is swung
round under the holding fingers (at most 0.4 rad off the neck's way), each of them reaches for it and hooks round it
(`HandSolver.Touch`, as a fretting finger reaches its string; a third round, after the user's still of fingers curled
into the palm beside the arm), its tip under the little finger, and they push it a little (a third of the tilt). In the picture only around the
stretches the hand works it (in 0.6 s before, out 0.6 s after). Sizes at the picking hand's scale. [EST: by eye.]

Simplifications: the fingers hold never needs the ring finger, so the fingers' plan is not told about it; the bar's
push in a hold moves the bar a little, not the hand; a bass with a bar is handled the same way (none in the songs).

## Test songs

In `~/Music/Fretbuzz/Songs` (tabs of mixed quality, user-supplied 2026-12-07). Times as played (no repeats in any).

| Case | Song (track) | Time (s) | Plan |
|---|---|---|---|
| Reach, dive on ringing strings | Bon Jovi, Wanted Dead or Alive (Lead) | 162.7 (open B/G/D to -6), 142.6 | Reach |
| Reach, the ending's octave dives | Van Halen, Eruption | 85.2, 86.8 | Reach |
| Reach, a dive after a note | Satriani, Surfing with the Alien (Lead) | 143.8 | Reach |
| Hold while picking (32nd runs with dives) | Eruption | 26.7, 37.6 | Hold |
| Hold, a dip on every picked note | Surfing (Lead) | 161.7-171.9, 212.8-222.3 | Hold (one grip over 47 and 40 uses) |
| Hold, no time to reach (harmonic dive 0.13 s after its note) | Surfing (Lead) | 133.6 | Hold |
| Bar vibrato | Eruption 12-15 (±2), Surfing 220.7 | | Hold |
| Pre-dive and release | Surfing (Lead) | 163.7, 221.2 | Hold |
| Fingers | any of the above with `Shots --fingers` | | |
| GP3 (no bar imported) | Vai, For the Love of God; Satriani, Always With Me; Van Halen, Ain't Talkin' 'bout Love | | none |

## Checked

Stills of reach (Eruption 85.8, Bon Jovi 162.9), hold (Eruption 37.7, Surfing 162.2), fingers (Surfing 162.2 and
143.9 with `--fingers`), tab stills (Eruption 26, Surfing 220.5); `Shots --check` on the three GP4 songs: off-fret 0.
`Shots --check` measures the fingers that hold the arm while the hand plays (`BarOff`: the farthest fingertip from the
arm's surface, mm; a line in the report when the part has a hold): Eruption 0 of 355 held frames more than 2 mm off
(worst 1.5), Surfing's lead 5 of 1443 (worst 2.6 mm, 93.1 and 100.2 s). The fist of a reach is not measured.
Unit tests: `GuitarBarTests` (joining, snaps, pre-dives, retiming, the import), the detection plan with a dive. **Not
heard** (the synth's dives), **not seen in play**, not judged against a real take.

## Open

- GP3 tremolo bars (alphaTab drops them): a reader of our own for that one effect, or a newer alphaTab.
- The picking hand's moves are not measured by `Shots --check` or `--flicks` (neither covers the picking hand).
- A Learn exercise to play with the bar (P10.4 has none: judging the bar's depth live is untried).
