# ADR 0013: the guitar as a controller

Date: 2026-11-19. Status: accepted (A4), thresholds to be confirmed by the user's test.

## Context

The player has a guitar in their hands and the keyboard out of reach. The shell (ADR 0012) is navigated with six
actions (up, down, left, right, confirm, back). Decided with the user: open strings are the buttons.

## Decision

**Mapping** (`GuitarButtons` in `Fretbuzz.Ui`), relative to the instrument's string count:

| Strings | lowest … highest |
|---|---|
| 4 | Back, Up, Down, Confirm |
| 5 | Back, Up, Down, Right, Confirm |
| 6 | Back, Up, Down, Left, Right, Confirm (E A D G B e in standard tuning) |
| 7, 8 | Back, then unused, then Up, Down, Left, Right, Confirm |

Up is the lower-pitched string of the pair: it is the upper one on the instrument as it is held.

**Hearing a pluck** (`OpenStringDetector` in `Fretbuzz.Analysis.Detection`), on the player's raw input:

1. An onset (`OnsetDetector`, as in latency calibration).
2. Two spectra: one window after the onset, one before. The window is ten periods of the lowest string (121 ms on
   a guitar in E), as in note detection.
3. Each open string's harmonic salience after the onset (S4's measure). The best one wins; of two strings octaves
   apart the lower one wins if it is there (a low string sounds every partial of the higher one).
4. It is accepted when all of these hold:
   - salience ≥ 6;
   - the salience of its odd partials alone ≥ 5.5 (the same note fretted an octave up has only the even ones);
   - it is ≥ 2 above every other pitch, each counted by the partials the string doesn't explain (a chord on the
     open string, a fretted note, another string ringing);
   - it rose by ≥ 0.1 over the onset (a string that only rings on is not a new pluck);
   - the same string was not accepted in the last 250 ms (a low string's own ringing can look like a second onset).

**Where it runs**: `GuitarNavigator` (AppCore) taps the active player's input while the audio runs and reads the
tap on the UI thread each frame; the shell turns strings into `NavAction`s and pushes them into `NavInput`. It is
off while a song is being played, while text is typed, while the developer tools show, and when the player turns
it off (`PlayerProfile.GuitarNavigation`). The tuning is the player's; a calibrated guitar's offset from the tuning
is used.

**On screen**: while it listens, the hint bar shows the strings that do each action as chips in the strings'
colours with their note names. A slider is adjusted with Up and Down after Confirm (for instruments without left
and right); the guitar moves a slider in 24ths of its range, because it can't auto-repeat.

## Measured

On the user's technique-tour takes (9 minutes of DI, `tools/Fretbuzz.Takes --open-strings`):

- Open strings charted alone: 8 plucks, 7 named, none named wrong. The one missed is palm-muted (its margin over
  other pitches is 0.7).
- Everything else, 133 onsets in the 7-minute take: 15 presses. All but one are open strings played off the chart
  or an E4 fretted on the B string, which is the high E's pitch. One (in a pinch-harmonic passage) is unclear.
- Chords on an open string, notes fretted between the open pitches, harmonics at the 12th fret and the note an
  octave above an open string press nothing.
- A press is reported 126 ms after the pluck on a guitar in E (the window plus 5 ms), 176 ms on a bass, plus up
  to a frame and an audio block.

## Consequences

- **A fretted note at an open string's pitch presses that string's button.** They can't be told apart reliably
  (string identification is 87.7 %, S4), and the hint bar says "strings", not "notes".
- Quick presses on a string that still rings depend on the small rise threshold; a muted hit between presses is
  the reliable way. To be confirmed on the user's guitar.
- Pausing a song with the guitar has no gesture yet: navigation is off while a song plays (M10).
- If stray presses turn out to be a problem while idling in menus, the fallback is a deliberate gesture to confirm
  (a strum), as noted in ADR 0012.
