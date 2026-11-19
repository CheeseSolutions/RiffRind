# ADR 0014: switching chains without a click; songs follow the chart's tones

Date: 2026-11-19. Status: accepted (A6); the dip's length to be confirmed by ear.

## Context

Decided with the user (ADR 0012): songs follow the chart's tones. A Rocksmith chart names tones ("Clean", "Dist")
and when they change; the player maps those names to presets, and the app switches while the song plays. Until now
`EngineCore.SetChain` replaced an input's chain between two blocks: fine for editing a pedalboard, but in the middle
of a held note the output jumps from one chain's signal to the other's, which clicks.

## Decision

**In the engine** (`EngineCore`): `SetChain` no longer writes the chain directly. It publishes it as *pending* for
that input. The audio thread fades that input's chain output to silence over 5 ms, swaps the chain at silence at
the start of the next block, and fades back in over 5 ms. `SetChain` returns when the audio thread has taken the
chain (it then disposes the blocks that were dropped, as before). Without a running stream (no callback for
50 ms) the chain is installed directly.

- Every chain change takes this path, also pedalboard edits: one code path, and no click there either.
- Blocks kept by id and type keep their instance and state across the switch, as before.
- No ABI change; nothing on the audio thread allocates, locks or waits.
- A true crossfade (both chains running for a few milliseconds) was not built: it doubles the DSP load at the
  switch and needs both chains' shared blocks duplicated. To revisit only if the dip is audible in real songs.

**In the app** (`SongTones` in AppCore):

- `Track.BaseTone` (new) and `Track.Tones` give the tone at any time (`Track.ToneAt`).
- `PlayerProfile.SongTones`: per song and track, tone name → preset name. A tone without a choice plays the preset
  of the same name if one exists, else the player's own tone; "my own tone" can be chosen on purpose.
- While the song's clock runs, the tone 30 ms ahead of the heard position is put on the active player's input with
  `ToneService.PlaySongTone`, which installs a chain without touching `PlayerProfile.Tone`. A paused song keeps
  its tone; leaving the Play screen or closing the song gives the player's own tone back. Editing the pedalboard
  during a song ends the song's tone (the player hears what they edit).
- The pause menu has "Tones of this song" (`SongTonesScreen`); a toast at the start says when tones have no preset.

## Numbers

- The dip: 240 samples down and 240 up at 48 kHz, plus the rest of the block in which the fade ends. At 128
  frames: 256 samples down (two blocks), swap, 240 up: the input is below full level for about 10.3 ms and fully
  silent for 16 samples. (Computed from the code; `A_chain_switch_dips_to_silence_instead_of_jumping` checks that
  the largest step between samples is one fade step and that the silence lasts at most a few blocks.)
- Not measured: how long building a chain with an amp model or an impulse response takes on the UI thread at a
  tone change. Blocks with the same id and file are reused, so only a preset with a *different* model loads one.

## Consequences

- A tone change costs a 10 ms dip of the guitar (not of the song's audio, which is mixed after the chains).
- `SetChain` blocks its caller for up to about two blocks plus the fade while audio runs (it was immediate).
- If loading a model at a tone change stalls a frame, the next step is to build the next tone's chain ahead of the
  change (the times are known from the chart).
- Songs without tone names (Guitar Pro, MusicXML, RB3) play with the player's own tone.
