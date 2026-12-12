# ADR 0015: music added to charts, and how it is synced

Date: 2026-11-19. Status: accepted (P1, asked for by the user); the sync's quality to be confirmed by ear.

## Context

Guitar Pro, MusicXML and some chart folders come without audio (PLAN §6 left this open: "synthesize backing, or a
sync-to-my-audio-file tool"). The user's library has both kinds next to each other, and wants to play the tab to
the record. A tab's times are its own: constant tempo, starting at zero. A recording starts anywhere, drifts, and
may be tuned differently.

## Decision

1. **The chart is moved onto the audio, not the other way round.** Sync points (chart time, audio time) make a
   piecewise linear map; the library retimes the whole `Song` through it when it imports. Everything downstream
   keeps its one assumption (ADR 0009): times are seconds into the song's audio. The audio is never stretched.
2. **Sync points sit on bars and are few.** No point: same times; one: a shift; more: the chart follows the
   recording between them. A player fixes a drift by moving the bar where they hear it.
3. **Kept next to the chart** (`<chart file>.riffrind.json`), not in the configuration: it belongs to the song,
   travels with the folder, and is the same for every player. The chart file is never touched.
4. **Listening first, hands second.** `AudioAligner` finds the map by itself (chroma time warping, then onsets,
   with a bar-level stage against half-beat slips) and says when it isn't sure; the screen's waveform, metronome
   and bar moving are for checking and for what it gets wrong.
5. **The recording's pitch goes into the parts' cent offset** (±1, ±2 semitones are found by listening), so the
   player tunes to the record and detection follows, as with Rocksmith's cent offsets.
6. **MP3 through NLayer (MIT), decoded whole.** Frame-wise seeking was measured up to 23 ms off; a synced chart
   can't have that. M4A (AAC) through SharpJaad (MIT) the same way, added the same day: the user's music is M4A.

## Considered

- *Stretching the audio to the tab's tempo*: needs a time stretcher, changes the sound, and the tab's tempo is the
  less true of the two.
- *`SongAudio.Offset` only*: enough for a recording at exactly the tab's tempo, which records made without a click
  aren't (the test song's beats run from 99 to 132 BPM against a tab at 125).
- *Tapping the beat while it plays* to place sync points: tap jitter is larger than what listening reaches (13 ms
  median), and it is work for every song. Could still be added for recordings listening can't handle.
- *Sync points in the player's profile* (like the song's tones): they would not travel with the song, and two
  players would sync the same file twice.
- *Beat tracking the audio* (PLAN's first idea) instead of matching the chart's notes: it finds beats, not which
  beat is bar 1, and guitars against a drummer is exactly where the notes say more.

## Consequences

- `Formats.Mp3` and `Formats.Aac` are new projects (ADR 0011: one per format), referenced by `Game` like Vorbis and Wem. Not linked
  into the NativeAOT engine.
- `SongLibrary` hands out retimed songs: `Open` for playing, `OpenChart` for the chart's own times.
- Listening is tuned on one rock song with a known truth and a few wrong pairs (docs/song-audio.md). Other styles,
  and tabs that differ from the record, will show where it needs more.
- Recordings with another structure than the chart are out of scope: the map only stretches.
