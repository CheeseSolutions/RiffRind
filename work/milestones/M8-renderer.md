# M8: Renderer and views

Songs play inside the app now. The engine mixes the song's audio with the guitar (one clock), and the Play tab draws the chart in sync: a 3D highway, a tab, a technical tab, or the highway with a tab underneath. A Calibration tab measures how late you hear the audio and see a frame on your own setup. Built on S5's choice: SDL3 + OpenGL 3.3 + our own renderer ([ADR 0010](../../docs/adr/0010-sdl3-window-and-rendering.md)).

## Using it

- **Songs tab:** select a song, then **Play** (audio only) or **Open in Play tab**. Songs without audio (Guitar Pro, MusicXML) run on a silent timer.
- **Play tab:**
  - track picker, play/pause, seek bar and song volume (shared with the Songs tab);
  - view: Highway, Tab, Technical tab, Highway + tab (**V** cycles);
  - note speed, tab speed, left-handed, low string on top, fret numbers on notes, fingers. All settings are saved;
  - **Space** plays/pauses, **←/→** seek 5 s. The last song and track reopen at start.
- **Calibration tab** (once per output device; the offsets are stored per backend + output):
  1. **Audio test:** clicks play; strum the guitar (or press Space) on each click. 16 strums after 4 warm-up clicks.
  2. **Video test:** silent; strum when a falling block hits the line.
  3. **Check:** clicks and blocks together, using both offsets: they should land at the same moment.
  - Both tests should use the same input. A key's own delay then cancels out of the views' sync. Your guitar is muted during the tests, so you don't line up its sound with the click.
  - Both offsets can be fine-tuned by hand.
- **App flags:** `--tab play|calibration|...`, `--seek <seconds>`.
- **Environment switches:** `RIFFRIND_VSYNC=0`, `RIFFRIND_FRAME_STATS=1`, `RIFFRIND_SCREENSHOT=file.ppm` (saves after 2.5 s, then quits).

## How sync works

- **Song audio** goes through the engine's song stream (ABI v7). This is shared memory with a stereo ring, fed by `SongPlayer` through `StereoResampler`. It is mixed after the taps (recordings stay guitar-only) and before the master volume.
- **The song clock:** each audio cycle publishes its cycle time and frame count (seqlock). The audio heard now is:
  `frames before the cycle + (now − cycle time − output latency) × rate`
  where output latency = the backend's reported latency + the calibrated **audio offset**.
- **The views** draw at the chart time heard now + the calibrated **video offset**: what will be heard when the frame reaches the screen.
- **Input timing (ABI v8):** taps publish each block's cycle time and start index, so any input sample has a CLOCK_MONOTONIC time. The calibration times strums with it; scoring (M9/M10) will use the same mapping.
- **Key presses** are timed from SDL's event timestamps (`KeyTimes`), not from the frame that saw them.

## Pieces

- **RiffRind.Render:**
  - `GameWindow` (SDL3 + GL 3.3), `ImGuiBackend`;
  - `Font` (stb_truetype atlas, Noto Sans under the OFL in `third_party/fonts`), `TextBatch`;
  - `BoxBatch` (instanced lit boxes with fog), `ShapeBatch` (2D);
  - `RenderTarget` (MSAA FBO), `KeyTimes`.
- **RiffRind.Views:**
  - `ChartData`, built once per track: sorted notes, chord frames, hand positions (`HandAt`: the chart's anchors, or the planned fingering's positions where the format has none, so a Guitar Pro chart's open strings are drawn at the hand like a Rocksmith chart's), rhythm onsets (`Rhythm`: written values quantized on the beat grid, rests, beat groups), next note per string;
  - `HighwayView`, `TabView` (plain and technical), `ViewPalette` (was `ViewColors`; one per theme since D10), `ViewOptions` (since cleanup 2; the profile's `ViewSettings` is in AppCore, see `work/milestones/cleanup-2.md`).
  - Nothing allocates per frame; draw time is about 1 ms.
- **RiffRind.Songs.Playback:** `SongPlayer` / `SilentClock` (`IPlaybackClock`), `StereoResampler`, `ClickTrack`.
- **RiffRind.Analysis.Timing:** `OnsetDetector` (strums, jump over the recent level, works over ringing chords), `TapAligner` (median offset and spread).
- **App:** `SongSession` (current song, clock, track, offsets), `PlayPanel`, `CalibrationPanel`.

## Highway

- **Neck:** frets, inlay lanes, strings at the now line, the hand-position zone, beat and bar lines with bar numbers.
  Since 2026-11-25 (`ux-cleanup`, asked for by the user) the frets narrow up the neck like a guitar's (`FretScale`:
  80 % of a real neck's 2^(−1/12) per fret, so the 24th is still a third of the 1st and readable), and the inlays are
  also on the neck itself: round dots between the middle strings (pairs on the octaves) just behind them.
  The neck always has 24 frets (more if the chart goes higher), and the picture never shows empty space past the nut
  or the neck's end: it slides along the neck instead, so low on the neck it shows as many frets as fit.
  Since 2026-11-26 (user: "any reason we are doing pixely things?") the inlays are truly round: `BoxBatch` cuts a box
  to `BoxShape.Disc` (standing) or `FloorDisc` (lying), smoothed over a pixel (alpha to coverage on opaque boxes).
- **Technique marks** over a gem (2D, `ShapeBatch`, under the text): the letter mark (PM, h, p, /, ...), a drawn bend
  arrow with the amount ("full", "½"), a vibrato wave, tremolo slashes; they used to be text only ("↑full", nothing
  for vibrato).
- **Notes:** gems, open-string bars, chord frames with names (repeats unnamed), high-density chords.
- **Tails:** one continuous path of boxes laid end to end (`BoxBatch` shears in x and y, so each box ends where the
  next starts), with a soft glow under it:
  - sustains;
  - slides, which rest on the fret, glide (smootherstep, in frets, so along the narrowing neck) and settle on the target;
  - bends, which lift the tail along the bend's curve, eased between its points (a late first point rises to it);
  - vibrato, small bends: the tail rises and falls (~18 pieces per period), swelling in over 0.2 s (up and back, a string is pushed one way only; it used to wave along the neck too);
  - tremolo, which dashes it (dashes fixed to the note).
- **Strings follow the hand** (2026-11-27, asked for by the user): while a fretted note bends or shakes, its string at
  the now line runs straight from the nut to the finger and from the finger to the bridge (past the neck's end), the
  corner where the note's tail is at the line (`StringPulls`, drawn with `BoxBatch`'s `slopeY`, a shear of y along x).
  A string in the way of a bend is pushed along to 0.06 below it, which may push the next. After the note the string
  settles over 80 ms. Open strings aren't pushed.
- **Ringing strings** (2026-11-27, asked for by the user, subtle): while a note sounds, the part of its string that
  speaks shimmers at the now line (`HighwayView.Ringing.cs`): a fretted note from its fret wire to the bridge (the nut
  side under the finger stays still; mirrored for left-handed, since it is measured from the nut), an open string from
  the nut (or the capo), a harmonic along the whole string with a still node at the touched fret, a slide from the fret
  it is passing. The string swings (`RingSwing`, reaching it within ~a fret of a still point, since the highway's bridge
  is far off) with a ripple along it, at a visible 9-20 Hz (higher strings and frets faster), and a faint translucent
  blur shows its reach on both sides. Strongest at the pluck, a steady ring through the sustain, then dying away
  (0.25 s, let ring 1.2 s, palm mute 0.06 s, dead notes barely); tied notes keep the chain's attack; the next note on
  the string takes over. Chart-driven, not from detection. The lit string of the note to play moves with it.
- **Gems ride their tails** (2026-11-27, asked for by the user): once a sustained note is struck, its gem stays at
  the now line for the whole sustain where its tail is (`Ride`, `RidingGem`): along the slide (as wide as the fret it
  passes), up with the bend and the vibrato. The hit/miss effect and the note to play follow it too. Notes without a
  sustain leave the line after their linger.
- **Gem faces** (2026-11-27, asked for by the user, after Rocksmith's notehead conventions): techniques are symbols on
  the gem (`HighwayView.Faces.cs`, 2D over the projected face, larger than the flat gem is tall, fading with the fog):
  ▼ hammer-on, ▲ pull-off, ▼ under a bar tap, a light X dead note, a dark X edged light palm mute, a ring harmonic,
  two rings pinch harmonic, S/P slap and pop, chevrons for a bend (one per half step, up, or down for a released
  pre-bend), an arrow toward a slide's target (dashed: unpitched). An accent is a white frame around the gem.
- **Look settings** (2026-11-28, `docs/look-settings.md`): the neck's shape is the gear's (presets or custom), the
  curve's direction became the facing (`ViewOptions.Facing`; what follows about `MiddleForward` and `ArchScale` as a
  constant is history), the fret wires stand on the board's side of the strings, fretted strings are pressed down.
- **Neck shape** (2026-11-27, asked for by the user; presets and inlay styles later): `NeckShape` holds a real
  neck's measures (string gap at the nut and the bridge, radius at the nut and the bridge, so compound radii work),
  `ViewOptions.Neck` picks it (`NeckShape.LesPaul` by default: 7.0 → 10.4 mm, 12"; `NeckShape.Flat` is the old
  highway). `NeckGeometry` maps it onto the highway: the gap at the nut stays 0.2, grows by the share of the way to
  the bridge, and the bottom row keeps its height (the strings fan upward); the radius bends the board with its edges
  toward the player (the middle further away) or, Profiles → Fretboard curve (`ViewSettings.Curve` →
  `ViewOptions.MiddleForward`), with its middle toward the player as on a guitar you look down at; 4× deeper than real (`ArchScale`; a real 12" board drops them half a millimetre). Everything on
  the strings goes through `StringY(s, strings, x)` and `LineZ(x, y)`: strings are drawn a fret per piece
  (`DrawString`), fret bars lean along the curve (`BoxBatch`'s new `slopeZ`, depth per unit height), tails, gems,
  chord frames, scale outlines and effects sit at their depth, and whatever lies along a string tilts with it
  (`StringSlope` → `slopeY`: gems, open-string bars, chord frame edges, outlines, hit effects, scale outlines).
- **The neck's ends** (2026-11-27, asked for by the user): the neck has `ViewOptions.Frets` frets (Profiles → Frets on
  the neck, `ViewSettings.Frets`, 22 by default; a chart that goes higher gets more, `Neck.Frets(chart, frets)`,
  and the camera re-plans when it changes). Behind the strings where no notes pass (`HighwayView.Ends.cs`): past the
  nut an open-book headstock, the strings fanning out at one slope to 3+3 tuner posts (`Post`; they never cross);
  past the last fret the board ends (`Overhang`) and the strings run on out of the picture (`StringsPastBoard`); the
  bridge isn't drawn, it stays at `FretScale.Bridge`, where a bent string's straight line ends (a drawn bridge just past
  the board made bent strings kink there). No body: a Les Paul body with pickups was tried and dropped, a coloured body
  draws the eye from the notes (user's call). The camera shows up to 1.0 past the nut (`EdgeMargin`) and may slide
  right as far as just past the board's end (`BoardMargin`).
- **Pre-bends:** a note struck bent (its first bend point at the attack) flies in at its bent height, and its string
  at the line goes up over the 0.35 s before it (not before the note before it on the string ends, `PreBendLead`).
- **Labels:** fret numbers and the bend amount, vibrato and tremolo marks over approaching notes.
- **HUD:** section, next section, time, track.
- **Camera** (`HighwayCamera`, reworked on `ux-cleanup`, 2026-11-25, after the user asked for a Rocksmith-like zoom):
  a path planned once per chart, so seeks, pauses, waiting and practice speeds need nothing of their own.
  - Every note starts as a stretch of its own: its fret, its slide target and the hand position at it.
  - Stretches merge in three cases:
    - **Same picture:** together they are hardly wider than either alone (`Slack`, up to `MaxKept`).
    - **Too short a stand:** the picture would stand still on a stretch for less than `MinSteady` (1.5 s) between its
      moves. This is how a wandering passage becomes one wide picture.
    - **Brief zoom:** a narrower picture inside a neighbour's would stand still for less than `NarrowSteady` (3 s),
      so the picture doesn't breathe in and out.
  - A merge goes to the neighbour where it costs the least widened picture × time, so a short wander doesn't widen
    a long, steady passage next to it.
  - A move goes through what both pictures hold. The edges that open up move first and are done `Ready` (0.6 s)
    before the new stretch's first note. The edges that close in wait until the old stretch's notes are over. Each
    edge moves one way, eased with smootherstep.
  - The zoom follows from the frame: the framed frets, plus `FrameMargin` on each side, fill the picture's width at
    the strings (`MinZoom` 0.6 to `MaxZoom` 3).
  - On real charts (Hurricane, Wanted Dead or Alive) it moves about 1 to 9 times a minute and is still 88–98 % of
    the time. Frames are 4–5 frets where the hand stays and up to ~18 in solos.

## Keyboard view

`Views/Keyboard/KeyboardView` (2026-12-01, [keyboard.md](../../docs/keyboard.md)): the keys across the now line, a bar per note
along its key's lane. It shares the highway's camera (`LaneCamera`), verdict timing (`NoteLook`), colours
(`ViewColors`) and words (`ChartHud`, `ViewTexts`), which moved from `Views/Guitar` to `Views`; the highway's
pictures are unchanged by the move. Stills: `tools/RiffRind.Shots --only keys`.

## Tab views

- **Tab:** fret numbers spaced by time past a playhead, in string colors. Sustains, chord names, sections, bar numbers, P.M./let-ring spans, bends, h/p arcs, slides and short marks.
- **Technical tab:** adds:
  - rhythm: stems, beams per beat, flags, dots and rests;
  - fingerings;
  - h/p labels, vibrato and tremolo marks, time-signature changes.
  - Triplets show as the nearest straight value.
- **String colors** start from the lowest string, so a bass matches the guitar and a 7/8-string adds colors below. Left-handed mirrors the highway only; tab reads the same for left-handed players.

## Tests

- **Engine:** song stream (mixing, fades, clock, flush), tap timing, ABI v8.
- **Playback:** resampler accuracy (sines at three rate pairs < 1e-5), player play/pause/seek/position/end, silent clock.
- **Views:** chart data (sorting, bounds, chord frames, hand look-up), rhythm quantization, onsets and rests, string links, string colors.
- **Timing:** onset detection on synthetic strums (within 1 ms, including re-strums over a ringing chord, no false onsets on noise), tap alignment (median, warm-up and stray taps ignored).

## Verified

By the user, 2026-11-16:

- **Stage 1:** the dev app on SDL3.
- **Stage 2:** song audio through the engine.
- **Stage 3:** the highway with a real CDLC and a Guitar Pro 4 file.
- **Stage 4:** tab and technical tab views, all in sync.
- **Stage 5:** calibrated by strumming; a song afterwards "feels spot on".

## Not verified yet

- Windows (WASAPI/ASIO song playback, Win32 window): postponed like M3.
