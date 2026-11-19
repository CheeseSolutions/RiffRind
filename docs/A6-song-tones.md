# A6: song tones

Branch `a6-song-tones` (on top of `a5-first-run`), 2026-11-19. Sixth and last milestone of the app shell (ADR 0012);
the design is in ADR 0014.

## What it does

- A chain switch in the engine dips the guitar to silence and back (5 ms each way) instead of jumping; this covers
  pedalboard edits too. The native engine was republished (`scripts/publish-engine.sh`); the ABI is still 9.
- Rocksmith tracks carry their base tone (`Track.BaseTone`) besides the tone changes.
- While a song plays, the preset chosen for the chart's current tone is on your input; your own tone is untouched
  and returns when you leave the song.
- Pause menu → "Tones of this song": choose a preset (or "My own tone") per tone name. A tone named like one of
  your presets uses it without asking.
- The Play bar shows the chart's current tone (in the accent colour while a preset plays for it).

## Checked here

- 487 tests, all passing. New: the engine dip (largest step between samples is one fade step, silence is short,
  `SetChain` returns after the swap), song tones against a fake engine (the mapping, switching just before the
  change, pause, release, the profile keeps the choices), the base tone from Rocksmith XML.
- The native engine loads and installs a chain; the developer Play tab and the song list are byte-identical to `main`.
- Screenshot of the tones screen for your Scorpions chart (it names one tone, "Dist").

Not checked here: the sound of a switch. No audio ran.

## To verify

See [the shell checklist](shell-checklist.md).
