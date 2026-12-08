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
- **Highway**: a gauge of its own lying on the floor (`HighwayView.BarLine.cs`), not on any string and not shaped
  like a note: 2.3 units toward the bridge from the highest fret played while the bar is used (fixed to the neck
  there, so it comes toward the player with the notes; anchored to the picture's edge it slid about with the camera),
  a thin rail where the bar rests and a translucent band from it toward the nut as far as the bar is pushed in (the
  other way when pulled; 1.6 units at most, less and less per semitone) with a bright edge, a knob where the edge
  meets now, and how far each use goes in steps at its deepest (-½, -1, +2). In the bar's teal (no string's colour;
  lavender was too close to the high E's). It is there 1 s before a use and 0.5 s after. Notes and tails don't move
  or change colour with the bar: up and down is a bend's, and a chord under the bar has one gauge, not a mark per
  note. (Until 2026-12-08 the bar sank the tails and gems and each use had a mark on its first note; the user found
  that misleading and noisy. A plain line read as a note's tail.)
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

`PluckPose.Bar` (the reach), `BarHold` (fingers on it while playing), `BarPush` (where the hand has it, semitones) and
`BarShown` (the bar's presence). What the views do with them (`HighwayView.Hands.Bar.cs`, `TremoloArm.cs`):

### The arm

A real one (`TremoloArmShape`, millimetres; the gear's setting on the Look screen, `NeckSettings.TremoloArm`,
`Shots --floyd`), drawn at the picking hand's scale so hand and arm keep their proportion:

| | Rod | Shows above the plate | Bend | Leg | Second bend | Held stretch | Tip |
|---|---|---|---|---|---|---|---|
| Stratocaster (default) | 4.8 mm (10-32 thread) | 18 mm of a 35–40 mm threaded leg | 80° (real ones 75–95°) | 100 mm | 8° | 65 mm | plastic, 9.5 × 28 mm |
| Floyd Rose | 6 mm | 18 mm | 80° | 85 mm | none | 65 mm | none |

Sources: Thomann and Fender (tremolo arm, American Standard), amplifiedparts.com (arm dimensions),
whammyparts.com (arm sizes FAQ), stratcat.biz (arm lengths and bends), StewMac (Floyd Rose arm). The bend within its
real range is ours: 80° puts the held stretch 26–38 mm off the strings, high enough for fingers to close under it.
The socket is 170 hand-mm toward the bridge from the pick, 11 mm past the highest string, in a plain plate 9 mm under
the strings with a saddle per string (the only hint of a bridge; it shows with the bar, and the picking hand comes
2.9 units into the picture so that it does; never nearer to the fretting hand than `HandsApart`, so in a narrow
picture like the look screen's the bridge stays past the edge: the hands lay on each other there, reported by the
user 2026-12-08). The arm has two movements, by one rule whoever holds it
(`TremoloArm.Build`): it **turns** freely about its riser, and it **pitches** with the bridge about the bridge's pivot
line (0.04 rad for a whole dive, half at 3.3 semitones: the same curve as the tails, `BarTravel`; less than a real
bridge travels, because the picture's fingers have little room over the strings). [EST: socket place, pitch.]

### The grip

One mechanism for hold and reach (`TakeBar`), built on `HandSolver.Wrap` (a finger closes round a rod: each bone in
turn bends from open until its pad lies on the rod; `docs/hand-anatomy.md`):

1. The hand turns 0.3 rad over the strings about what it plays with (the pick stays on its string): its fingers run
   30° off the arm otherwise, and a finger closes round a rod it crosses, not one it lies along.
2. **Hold** (the hand plays): the hand rolls about the pick until the crook of the holding fingers (6 mm before the
   middle joint, on the first bone's pad) is as far off the strings as the arm is; the arm swings in its socket to
   pass through the crook; the hand goes along the arm to have it by its end (the holding finger nearest the neck
   5 mm before the end, so the fingers that play are past it). Ring and little finger hold with a pick, the little
   finger alone with the fingers.
3. **Reach** (nothing to play): the same hand, forearm and pick are carried to where the arm rests (0.08 rad toward
   the low strings); middle, ring and little finger close on it, thumb and index keep the pick. The hand goes with the
   arm as it pitches.
4. The fingers close (`Wrap`), on the tip where they are over it; holding fingers are drawn solid (`Grips`).

The arm has its own batch: drawn before the hand (it shows through the ghost) and again after it.

The demo has a passage for it (`DemoChart`, "Tremolo bar": three picked notes with a dip each, held; then a long
note dived a fourth, reached for), so the Look screen's preview cycles through it and the stills catalog draws it
(`Shots --only hands`, both facings).

### Measured

`Shots --check` reads `HighwayView.BarGrip` on every frame a hand has the arm fully, and reports three counts, all of
which must be 0: a holding finger more than 1.5 mm **off the bar** (its surface to the rod's, or past the arm's end),
a bone of the hand more than 1.5 mm **in the bar**, a holding finger more than 1.5 mm **in the strings or the body**.

### What was tried before

Four rounds, each rejected by the user: a stick out of the bridge; an arm by eye, held upright; the arm along the
strings with fingers curled beside it; fingertips placed on the arm (`HandSolver.Touch`). They failed for one reason:
a fingertip at a point is not a grip, and nothing measured whether the hand had the arm. What the measures then
showed, in order: the fingers lay nearly along the arm; with the arm at a fixed height and the hand bobbing 15 mm per
stroke, the rod was at a knuckle one moment and out of reach the next; a rod near the knuckle sends the rest of the
finger into the strings. Hence the turn, the solved roll and the crook.

Simplifications: the fingers hold never needs the ring finger, so the fingers' plan is not told about it; a bass with
a bar is handled the same way (none in the songs); from the player's side the arm is drawn in front of the fingers
that are in front of it.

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

Stills of reach (Eruption 85.8, both facings), hold (Eruption 14.6, 37.7, both facings), fingers and the Floyd arm
(Eruption 14.6 with `--fingers`, `--floyd`), tab stills (Eruption 26, Surfing 220.5). `Shots --check` on the three
GP4 songs (Eruption also with `--fingers`): off-fret 0, and the three bar counts 0 (Eruption 557 frames on the bar,
Surfing's lead 1520, Wanted Dead or Alive 50); joint snaps unchanged (112, 253, 35).
Unit tests: `GuitarBarTests` (joining, snaps, pre-dives, retiming, the import), the detection plan with a dive,
`HandSolverTests` (a finger closes round a rod in its crook, stays open for one it cannot hold), `TremoloArmTests`. **Not
heard** (the synth's dives), **not seen in play**, not judged against a real take.

## Open

- GP3 tremolo bars (alphaTab drops them): a reader of our own for that one effect, or a newer alphaTab.
- The picking hand's moves are not measured by `Shots --check` or `--flicks` (neither covers the picking hand).
- The grip is unseen in motion: stills only.
- A Learn exercise to play with the bar (P10.4 has none: judging the bar's depth live is untried).
