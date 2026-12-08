# The look of the highway and the keyboard's lanes

The two lane views (the guitar's highway, the keyboard's lanes) were drawn from flat-coloured boxes under one light
with no highlight, no rounded edge, no shadow and no surface, on one clear colour. This is the round that gives them
light and materials. The user's decisions (2026-12-08): materials are worked out in the shaders (no texture assets);
the new look replaces the old one, with one switch for the light notes throw; the round covers the guitar's neck and
lane, its notes and verdicts, the keyboard's keys and lanes, and the words over the picture.

Seen in stills only. Nothing was seen in motion or played.

## The rules of the look

1. **Value order:** backdrop < lane < instrument (wood, keys) < notes < the note at the line. Materials are dark and
   low in saturation; only notes and what answers them are saturated or give light.
2. **Detail where the eye rests, not where it reads.** Grain, windings and pearl are on the instrument in front of
   the now line. The lane the notes travel down has none.
3. **Depth instead of more lines.** A gem's shadow on the lane says which fret it is over; a highlight says a string
   is round.
4. **Motion only on events.** Nothing shimmers at rest. A verdict's effect lasts `NoteLook.Effect` (0.45 s).
5. **No scenery** (ADR 0017; the Les Paul body was dropped for drawing the eye). The backdrop is light, not things.
6. **String colours are identity** and are not touched by a material: winding and highlight change value only.

## What it is made of

**The light** (`Render/Shaders.cs`, `Lighting.Glsl`, shared by boxes, capsules, hands and the backdrop:
`code-quality.md` §1's one home for lighting). `Lit(colour, n, world, gloss)`: one directional light, the sky's cool light from above and
the floor's warm one from below on what it doesn't reach, a highlight and a little mirrored sky on what is glossy.
Colours are lit as light (squared, then rooted back), so a colour handed in is the colour seen in full light and the
picture's brightness is what it was. The hands keep their own `Diffuse` and rim (`Rim` is now the shared function).
A batch is drawn in a `Scene` (camera, eye, light, fog, the picture's size and where the lane runs out);
`Views/LaneScene.cs` makes it for both views.

**The backdrop** (`Render/Backdrop.cs`, `BackdropAt` in the lighting): a dark ground, lightest in a band where the
lane runs out, darker toward the corners, with less than a level of noise against banding. The fog fades things into
the backdrop behind their own pixel, and eases in and out instead of running in a straight line.

**Shapes** (`BoxShape`, all in `BoxBatch`'s one shader, one instanced draw per pass):

| Shape | What | Used for |
|---|---|---|
| `Rounded` | a box with edges and corners rounded by `Surface.Radius`: the ray through the pixel is walked through the box's own (sheared) space to a distance field; lit by that surface's normal | gems, note bars, keys, the keyboard's cheeks |
| `RodX` / `RodY` / `RodZ` | rounded across only, flat at its two ends, so pieces laid end to end are one rod | strings, fret wires, the nut, tails, the lanes' rails, the keyboard's hit line |
| `Soft` / `FloorSoft` | no body: a patch that fades out toward its edge, standing or lying; optionally only a ring of it | shadows, halos, light on the floor, verdict rings, chord frames |
| `FloorStrip` | a patch that fades out across x only | the light under a tail |

The depth written is the box's, not the rounded surface's (at most a radius off).

**Materials** (`Material` + `Surface`; the views name theirs once in `Views/Surfaces.cs`): `Wood` (grain along the
neck, pores), `Wound` (windings as ridges; the low strings of the instrument's `StringSet`, drawn several times a
real winding's size like the string itself), `Pearl` (a sheen that changes with the angle), `Felt`, and `Plain` with
a gloss (steel, bone, lacquer, ivory; ivory darkens toward its two sides, where keys stand side by side). Every
detail fades out where it would be finer than the picture (`shown()`), so nothing crawls in the distance or in a
small picture.

**Passes** (`BoxPass`): opaque, translucent, and `Light`, which adds its colour to the picture. Glow is light now: it
reaches past the thing that gives it, the order doesn't matter, and no extra framebuffer is needed. A blur-chain
bloom was not built.

## What changed in the pictures

**Guitar neck and lane** (`HighwayView.Neck.cs`, `.Ends.cs`): the board is wood with a bone binding along the edge
under the strings and the strings' shadow on it; fret wires and the nut are rods; inlays are pearl; strings are
round wires, wound where the set's are; the headstock is lacquered, its posts steel; the lane has a steel rail
along each edge; the hand's zone has crisp sides; beats are one shared line (`LaneScene.Beat`).

**Guitar notes** (`HighwayView.Notes.cs`): one `Gem` for every gem (flying, riding, waited for, judged): a rounded
glossy bead that throws a halo of its colour near the line and while it sounds, with its shadow on the lane under
it. Tails are round ribbons with their light under them. A chord's frame is a pane with rounded corners and a fine
edge instead of a box between two bars.

**Verdicts** (`Views/JudgedLook.cs`, both instruments; PLAN M10's owed design pass, first version): a hit flashes
the note's own colour along where it was struck, opens a ring around it that turns green, and on the guitar the gem
rises out of its place as it shrinks while green light falls on the board. A miss is a short red mark; the gem,
dimmed, slides on. No translucent boxes any more.

**Keyboard** (`KeyboardView.cs`): white keys are polished and rounded, black keys lacquered with a front that leans
back and a shadow on the whites; a felt strip and a bright rail where the notes arrive; a case under the keys and a
cheek at each end; a hairline between white keys' lanes and every other octave a shade lighter; note bars are
rounded beads with a shadow; a sounding note throws light on its key and on the lane before the line; each ghost
hand takes a third of its notes' colour (which was open in `keyboard-hands.md`).

**Words** (`TextBatch.Add(..., edge: true)`): the title, the passage, the score, fret numbers and chord names have
a dark edge, so they read over wood, keys and notes alike. No plates behind them: they would be more things in the
picture.

**The setting:** `ViewSettings.Glow` ("Notes glow", on both Look pages, default on). Off: no halos, no light under
tails or on keys, no light on the board from a hit; the verdict's flash and ring stay.

## What it costs

`RenderTarget` can time itself on the graphics card (`GpuTime`; `FRETBUZZ_FRAME_STATS=1` prints it, `Shots --song …
--at … --gpu` measures a moment). The numbers known before were the CPU's time for the draw calls only (about 1 ms).

Hurricane's lead with both ghost hands, this machine, 4× MSAA, the average of 20 draws of one moment:

| Picture | 43.40 s before | after | 171.55 s before | after |
|---|---|---|---|---|
| 1280 × 720 | 5.22 ms | 5.29 ms | 6.58 ms | 6.73 ms |
| 1920 × 1080 | 9.57 ms | 9.66 ms | 12.50 ms | 12.65 ms |
| 3840 × 2160 | 32.53 ms | 33.01 ms | 44.50 ms | 45.34 ms |

The new look adds 1 to 2 %. **The picture was already expensive before it**, which nobody had measured: a 4K
highway takes two to three 60 Hz frames, and 1080p leaves little of one. Where the time goes was not measured; the
ghost hands' ray march over their bounding spheres is the likely place [INF: ADR 0017 describes its cost per pixel;
no measurement with the hands off was made]. That is its own task: measure with the hands off, then march at a lower
resolution or in a tighter bound.

## The proof

`scripts/prove.sh`: the groundwork commit (palette, `Scene`, GPU time) against the commit before it: every listing
the same, 0 of 574 stills changed. The look itself: the listings, the fingering and the hand checks the same (the
look changes no geometry a hand is placed by); the stills changed, as meant.

## Not done

- Wood by neck preset (maple for a Strat, ebony for a classical) and inlay styles per preset (`look-settings.md`).
- Slots in the nut; the hands' shadow on the board and on the keys; the hands in the new light (`Lit`).
- The staff view's frame and now line.
- Translucent boxes are still drawn unsorted.
- The picking hand, the tremolo arm, the pick and the technique marks are as they were.
- Bloom. The verdicts with a streak's milestones.
- By eye and in motion: everything. In particular whether the halos near the line help or distract in dense
  passages, whether the windings shimmer while the camera moves, and the verdicts' timing.
