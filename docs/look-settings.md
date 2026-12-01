# Look settings and string enhancements

Asked for by the user (2026-11-28): the highway's looks had grown one by one (neck shape, ringing and bent strings,
ghost hands, the board's curve, handedness, string order, scale outlines), only some were settings, and nobody had
looked at them together. Two things were wrong with the strings: they ran through the fret wires, and a fretted
string wasn't pressed down. Branch `look-settings`. **Checked in stills only (the catalog below), not played.**

## Decisions (with the user)

| Question | Decision |
|---|---|
| Which way the neck looks | One setting, `ViewSettings.Facing`, replaces "Fretboard curve". **Away** (default): the player's own view through the neck: the board's middle is furthest away, the strings lie beyond the fret wires, fingers come from behind and press toward the player. **Toward**: the mirror image in depth: middle forward, strings in front of the wires, the hands on the camera's side. |
| Where the neck's settings live | On the gear (`Gear.Neck`, a `NeckSettings`): the neck belongs to the instrument. Handedness, string order, facing and the switches stay in the profile's `ViewSettings`. A view without a gear (a guest, the sync screen) gets the default neck (`SettingsStore.NeckOf`). |
| How detailed the neck is | Presets (`NeckShape.Presets`: Les Paul 12", Stratocaster 9.5", Modern 16", Compound 10"-16", Classical flat, Flat) or **Custom**: radius at the nut and the bridge (or flat), string spacing at both ends, thickness, and how many times stronger than real the curve is drawn (1-4). Frets on the neck are the gear's too. |
| Where they are set | A screen with a live preview: `LookScreen` (`--screen look`), opened from Profiles → Highway look and Gear → Neck on the highway. |
| Pinch-in | A switch (`ViewSettings.StringPress`), on by default. |

New switches in the profile: `RingingStrings`, `StringBends`, `StringPress` (with the old `GhostHands`,
`ScalePositions`, `ShowFretNumbersOnNotes`). No migration (standing decision): `Frets` and `Curve` in an old profile
are ignored.

## Strings and fret wires

The strings stay on the plane everything rides on (`NeckGeometry.ArchZ`). The **fret wires moved off it**, to the
board's side (`NeckGeometry.CrownZ`/`WireZ`/`BoardZ`, by `Face`: +1 toward the camera when the neck faces away, -1
when it faces the player), following the board's radius as before. The nut stays among the strings (they lie in its
slots).

- Away, the wires pass in front of the strings: they are slimmer there so the strings read.
- The inlay dots are in the board's face when the neck faces the player; seen through the neck they stay just behind
  the strings (in front they covered the notes). The headstock always stands behind the strings. Both are liberties.
- **The action is drawn several times a real one** (`NeckGeometry.Clearance`, `WireHalf`), like the board's curve:
  the camera looks nearly along the depth (about 17 degrees down), so a depth of d shows as about 0.3 d on the screen.
  At a real action neither the gap nor the pinch-in could be seen.

## Pinch-in

A string held down runs from the nut over the crown of the wire behind the finger, onto the board at the finger, up
onto the crown of the wire in front (where it sounds from) and from there straight to the bridge (`StringPress`,
tested). Where it comes from:

- **With ghost hands**: the fingertips. Their layout (`HighwayView.LayoutHands`) now runs before the strings are
  drawn; `DrawHands` only draws. A finger presses by `Press x Placed`, a barre every string it lies across, the
  picking hand's tapping finger its string. Not pressed: a natural harmonic (`FingerPose.Wire`) and a dead note
  (`FingerPose.Light`, new: the finger only lies on the string). The fingertip goes down with its string.
- **Without**: the chart (`HighwayView.ChartPresses`): each string's latest note while it is held (as long as the
  fingering keeps a finger on it, `Fingering.HeldUntil`), in the middle of its fret, along with its slide; the next
  note from 60 ms before it. Open strings, natural harmonics and dead notes aren't pressed.

Several fingers on one string each press it; the string takes the deepest at every place. `BoxBatch` got a slope in
depth along x (`slopeXZ`) so a string piece can run toward the board. While a note sustains, its gem covers most of
its fret: the pinch shows at the gem's sides and after short notes.

## The hands and the facing

`HighwayView.Hands.cs` places everything off the strings' plane by `Front` (the board's side): facing the player the
hands are the mirror image in depth, on the camera's side. `NeckShape.ThicknessMm` places the thumb (the neck's back).

A pressing finger always reaches its string (2026-11-28, the user's report: the pinky in Hurricane's intro, the ring
and little fingers of a full barre chord ended two strings short). The hand used to drop back from the neck's edge
until a barring index lay straight, which put the shorter fingers out of reach; now it comes back as far as the
shortest-reaching pressing finger needs (`DrawNeckHand`, the last pass before the palm's smoothing). The cause was
in the barre itself: the last bone was stretched from the tip to the last string covered (five string gaps for a
full barre) and the other two bones hung past the neck's edge. Rebuilt after two more of the user's reports (a folded index, then one
lifted off the G, B and high E strings): a barre is a line along the fret (`BarrePoint`: straight across the strings
at the tip's fret, on the board's curve). The last bone always lies on it; across many strings (`WholeFinger`) the
middle bone does too and only the first runs on to the knuckle, and **the hand lines up with it**: the barring
finger's knuckle goes toward its fret past the neck's edge, as far as the other pressing fingers can still get to
their frets without leaning further sideways than their spread and a little (`SplayBeyond`; the user: the middle
finger "bends unreasonably"); the barring finger's first bone leans for the rest. Over two
or three strings the rest of the finger still arches up to the knuckle as before. Bones keep their lengths.

The full barre's posture, rebuilt once more from the user's photos of a real one (2026-11-28; the fingers beside the
barre "crook into a weird posture", "the barre index can go much higher, relieving the other fingers"). The
highway's frets are about 1.5 times wider for the hand than a real neck's, so fingers bound to the barre's fret
could not get to theirs by leaning. Now, in `DrawNeckHand` and `LayoutHands`, all eased in by how full the barre is:
- the barring finger goes on past the last string, its tip beyond the neck's far edge (`BarrePast`, up to 1.3 of its
  last bone), so the hand stays close under the neck;
- there the other fingers come down curled (`BarreCurl`: tips as near as 0.42 finger lengths to their knuckles, 0.6
  without a barre);
- the hand turns toward the other fingers' frets (`HandTurn`, at most 0.4 rad), the barring finger's knuckle staying
  at its fret: the fingers go side by side, none leans from its knuckle alone (this replaces `SplayBeyond`);
- the barring finger lies right behind its wire and the others nearer the middle of their frets (`FullBarre`), as in
  a real barre chord.
Other chords are placed as before.

Wanted Dead or Alive (the user, 2026-11-28: "broken fingers" at the F chord, the Cadd9 to G change "just slides"):
- The F is strummed in parts (four strings, then six). `HandMotion` made a new hold of each, so the barring index
  hopped between two strings it already covered and the hand flipped between the barre's posture and the plain one.
  A note at the hold's fret under its barre now continues the hold, and a strum that covers a string already under
  the barre grows it (`Under`); a finger going over to the next string (Cadd9 to G) is still a move.
- A finger changing strings lifts off in an arc: `FingerPose.Lift` (0 on a string, 1 at the top; along one string
  it stays 0), drawn further off the strings and curled back toward the hand's edge (`LiftOff`, `LiftBack`), and it
  takes 70 ms longer (`Travel`).
- `tools/Fretbuzz.Shots --song <file> --at 74.4:74.7:0.03 [--close]` writes stills of a real song (a film strip of a
  change); `tools/Fretbuzz.Takes --fingering <song> --poses` lists the barre too.

The same song's G before the F (3 2 0 0 3 3; the user: "not correct in any quality"): the planner, already on its
way to the F's position, gave the ring finger both fret-3 notes on the low E and the B string, a barre across two
open strings. `FingeringPlanner.Enumerate` never looked under a barre: now no finger lies across a string that
sounds open or lower in the chord (`Lies`), and a little-finger barre is dear (`PinkyBarre`). Hurricane's scores are
unchanged (lead 98.6 %, rhythm 100 %). Tests: `FingeringTests`.

The last round before the merge (2026-11-28, asked for by the user: idle fingers "look like they need to finger
something down"; then a check of both of the user's songs):
- A finger with nothing to play leans back, well off the strings (`FreeBack`).
- Low on the neck the highway's frets are wider than the hand: within its fret a finger comes down where the hand
  has it (between a third of the way in and just behind the wire; `LayoutHands`), instead of splaying.
- The hand is centred on its pressing fingers, is never further behind them than `PalmBehind` (in a slide it goes
  with them), comes no closer than a curled finger allows, and turns when one finger is short of its string while
  another is fully curled (the little finger on a low string, the middle one on a high one).
- Two whole-song checks: `tools/Fretbuzz.Takes --fingering <song> --check` (the plan, every part: jumps, crossings,
  spans, a finger lying across a string that sounds lower, notes without a finger) and
  `tools/Fretbuzz.Shots [folder] --song <song> [--track name] --check` (the drawn hand: where a pressing finger was
  bent out of shape, `HighwayView.HandStrain`, in finger lengths). Run both after a change to the hands. On the
  user's songs what is left is brief (a few frames at a shift), except Hurricane's 12-fret slide at 194 s.

Twitches (2026-11-28, the user saw the hand "spazzing out" at the end of Hurricane's solo and snappy moves after it):
- `Shots --song <song> --check` also lists where the hand jerks: the knuckles' way and the hand's turn per frame at
  60 fps (`HighwayView.HandKnuckles`/`HandAcross`; `--from`/`--to`, `--all`, `--trace`). Long runs are shifts and
  slides; a single frame that stands out is a twitch.
- In the 12-fret slide the fingers still on their way pulled the hand back: while a finger presses, only pressing
  fingers say where the hand is (`Say`).
- Between two notes of a quick passage the hand wandered a fret toward its position and snapped back at the next
  note: a finger over its place now holds the hand as firmly as one that presses.
- A barre letting go swung the hand back about 22° within one frame (Wanted Dead or Alive): the hand's turn follows
  over time, like the palm.
- A finger hopping to the next string in quick playing hardly lifts (`QuickHop`/`CalmHop`); the full arc is for a
  calm change.

Known: with the low string at the bottom the fretting hand lies over the arriving notes (already open in
`docs/ghost-hands.md`); a new profile still starts that way.

## The catalog

`tools/Fretbuzz.Shots` draws stills of the highway across the settings and writes them with an `index.html`:

    dotnet run -c Release --project tools/Fretbuzz.Shots -- [folder] [--only <group>] [--size 1280x720]

Default folder `~/.cache/fretbuzz/shots`. It needs a display (a hidden window gives the graphics context) but no
song: it draws `Fretbuzz.Game.DemoChart`, a song made in code that goes through an open chord, a barre, a bend, a
pre-bend, a slide, vibrato, harmonics, dead notes, hammer-ons, taps, a scale run and palm mutes (the look screen's
preview plays the same). Groups: the base settings on every passage; facing x handedness x string order; neck
shapes (close-ups) and thickness; pinch-in (hands x switch x technique, close-ups); bends and ringing; each switch
off; instruments (4 to 8 strings, frets). The base is the game's defaults with the low string on top.

## Tests

`StringPressTests` (every string clears the wires on every preset in both facings; the pressed string's shape),
`NeckShapeTests` (the mirror image, presets, exaggeration), `DemoChartTests` (the demo builds for 4-8 strings; a
dead note is only lain on), `SettingsTests` (a gear keeps its neck, a profile its look, out-of-range values are
repaired).

## Open

- Played by nobody yet; the pinch-in's strength and the wires in front of the strings (Away) are the user's to judge.
- `tools/Fretbuzz.Takes --motion` was not rerun (the fingertip layout moved, its arithmetic didn't).
- Inlay styles per neck preset; a bridge; the low-string-at-the-bottom hand.

## Fret spacing (2026-12-01)

The frets are drawn as far apart as a real neck's (the user's decision after seeing Hurricane both ways): the
default of "Frets drawn wider" is 0 %; 100 % is the classic highway (wider, narrowing less up the neck).

How far apart a real neck's frets are is its scale length, and that is the gear's own
(`NeckSettings.ScaleLengthMm`, the "Scale length" slider): the one number the highway spaces its frets by and the
fingering is planned for. Choosing a neck shape sets it to that neck's (`NeckShape.ScaleLengthMm`: Les Paul 24.75",
classical 650 mm, the others Fender's 25.5"; the figures are `HandReach`'s constants); the slider changes it for
any shape (a baritone, a short scale). Presets describe a guitar's neck: on a bass the same neck is longer by as
much as basses are (`Gear.WithNeckPreset`: 25.5" becomes 34", a Les Paul's 24.75" becomes 33"), a new bass gets
such a neck, and the length follows when a gear changes instrument.

The planner reads it: `PlayedBy.GuitarScaleMm` (from the seat's gear, `GuitarSupport.PlayedBy`) →
`GuitarChart.ScaleLength` → `HandReach`. It is the neck in the player's hands, whichever instrument the part was
written for; without a gear (tools, tests, the sync screen) it is the usual one of the part's instrument
(`HandReach.UsualScale`: 648 or 864 mm). Nothing in the plan assumes a fixed neck any more: fret widths and how
many fingertips a fret holds are the reach's (`HandReach.FretWidth`/`Fingertips`; `RealNeck` keeps only the heel's
fret), so a bass's bend helpers count with a bass's frets. Measured (`tools/Fretbuzz.Takes --fingering ... --score
--scale <mm>`): the sample blind 83.18 % at 648 mm (83.17 before: the bass's frets), 83.21 % at 628.65;
Hurricane's lead 95.81 % at both.

A `machine.json` written before this keeps its saved 100 % and 648 mm (nothing is migrated): set the sliders on
the Look screen.

Stills: `tools/Fretbuzz.Shots --only frets`; a song either way with `--song <file> --at ... --widening 0..1`.
Stills of a song are fingered for the neck they draw. Hurricane's lead with the default neck (`--check`): 0 out of
shape, 0 off-fret, 887 jerks (1367 with the classic frets: shifts are shorter), 138 snaps.

## Strings (2026-12-01)

Gear → Neck on the highway → "Strings": the gear's string set (`GuitarSetup.Strings`; empty: the instrument's usual
one, 10-46 or 45-105), listed with its total tension for the gear's tuning and scale length. It decides what bends
and strokes ask of the ghost hands ([string-forces.md](string-forces.md)); nothing else on the highway changes with
it. The preview has four passages for it: Light bend, Heavy bend, Double-stop bend, Soft and hard strokes.
