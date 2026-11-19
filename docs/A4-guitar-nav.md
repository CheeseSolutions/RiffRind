# A4: navigating with the guitar

Branch `a4-guitar-nav`, 2026-11-19. Fourth milestone of the app shell (ADR 0012); the design and its measurements
are in ADR 0013.

## What it does

- Plucking an open string presses a button in the menus: on a six-string, low E = back, A = up, D = down, G = left,
  B = right, high E = confirm (other string counts: ADR 0013). It follows your tuning.
- While it listens (audio on), the hint bar shows the strings in their colours next to what they do.
- Off while a song plays, while you type in a text field, in the developer tools, and with Settings → Display →
  "Navigate with the guitar".
- A slider can be adjusted with up/down after confirm (and confirm or back to finish); the guitar moves sliders in
  larger steps.
- `tools/Fretbuzz.Takes --open-strings [--list]` shows what the detector makes of recorded takes.

Pieces: `OpenStringDetector` (Analysis), `GuitarNavigator` (AppCore), `GuitarButtons` and the hint chips (Ui),
wiring in `ShellApp`.

## Checked here

- 480 tests, all passing: synthetic plucks of every string on guitar and bass, repeated presses, fretted notes and
  chords that must press nothing, a detuned guitar, no allocation; the navigator against a fake engine (listens only
  when it should, follows the tuning); the mapping for 4 to 8 strings, slider adjusting, the hint chips.
- Your four recorded takes: see "Measured" in ADR 0013.
- The developer tabs and the song list are byte-identical to `main`.

Not checked here: a live guitar. Everything above is from recordings and synthetic signals.

## To verify (cable plugged in, audio on)

1. Main menu with the guitar only: D and A move, high E opens Songs, D/A through the list, high E plays, and after
   the song (or Esc on the keyboard to pause) high E / low E work in the pause menu. Low E goes back.
2. Settings with the guitar: G and B change a choice; high E on a slider, then A/D to change it, high E again.
3. Noodle for a minute on a menu (riffs, chords, fretted notes): how often does something get pressed that you
   didn't mean? Open strings in the riff will press, and so will a fretted note at an open string's pitch (5th fret
   on the next lower string).
4. Quick repeated presses on one string (down, down, down through the song list): are any dropped?
5. A different tuning (Settings can't change it yet: use the tuner tab in the developer tools), e.g. drop D: the
   low D goes back.
6. Turn "Navigate with the guitar" off: plucks do nothing and the chips disappear.

If presses are dropped or stray, a short take helps me tune it: record one in the developer tools (Play tab,
"record take") or tell me roughly what you played.
