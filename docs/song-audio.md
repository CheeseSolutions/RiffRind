# Music for charts without audio

A Guitar Pro tab, a MusicXML file or a chart folder without audio runs on a silent timer. The player can add the
song's recording to it and line the two up: Songs → the song → **Add music** (later: **Music and sync**).
Part of P1; decided in [ADR 0015](adr/0015-added-music-and-sync.md).

## Using it

1. **Choose the music file**: MP3, M4A (AAC), Ogg Vorbis or WAV. The list shows audio files next to the chart, in the song
   folders and in the music folder, the names that fit the song first. A path can be pasted into the search.
2. RiffRind **auto syncs**: it listens where the recording plays the chart's notes ("Auto sync" does it again). It
   says so when the recording doesn't seem to be this chart; then nothing is changed.
3. **Check it**: Play (or Space). On top is the part as the game will show it with this music (the highway and/or
   tab of the first seat's view; "Part" chooses which): the notes should reach the line as they sound. Under it the
   strip shows the waveform around what is heard (the green line), the chart's bars (numbered) and beats, the
   part's notes along the bottom, and sync points as squares. A metronome clicks on the chart's beats: the clicks
   should fall on the music's beats. The clicks are mixed into the music, so they don't depend on the latency
   calibration; the notes on the highway do (Settings → latency), exactly as in the game.
4. **Move what is off**, while it plays or paused. "What moves" says what a move takes along:
   - **Everything**: the whole chart, the same shift everywhere (auto sync a few ms early or late all along).
   - **From this bar on**: this bar and the rest of the song; what comes before stays where it is heard (a live
     recording that drifts after a pause).
   - **Only this bar**: that bar line; the bars around it stay.

   Ways to move: drag the waveform (the bar nearest to where it is grabbed follows the pointer), the slider
   (Left/Right, 5 ms), the wheel over the waveform, or , and . anywhere (5 ms; with Shift 50 ms). PageUp/PageDown
   skip 5 s. The bars that must stay get sync points where they are, so nothing else moves (`SongSyncEditor.Move`).
   "Remove point at bar N" puts that bar back onto the line between its neighbours; "Part's first note is here"
   moves everything so that the first note of the part shown is at the green line.
5. **Save and go back** (Esc does the same). "Remove the music" takes it off again.

If the recording is tuned differently from the chart (a band that tuned down to E♭ for it), the screen says so.
The song's parts then carry that as their cent offset: tune to the recording, and detection listens there.

## How it is kept

Next to the chart, `song.gp5` → `song.gp5.riffrind.json`:

```json
{ "version": 1, "songs": { "0": { "file": "song.mp3", "semitones": -1, "points": [[13.833, 0.4225], [15.75, 2.3515]] } } }
```

- `file`: relative when the audio is in or under the chart's folder (the folder can move), else the full path.
- `points`: `[chart seconds, audio seconds]`. None: same times. One: a shift. More: straight lines between them,
  the outer stretches carrying on at their tempo (`SyncMap`).
- The song library stamps this file with the chart, applies it when it imports (`AddedAudioFile.Apply`): the song
  it hands out is **retimed to the audio** (`SongRetimer`), so everything after it (views, detection, tones) sees a
  chart timed to its music, like a Rocksmith one. `SongLibrary.OpenChart` gives the chart as its file has it, for
  syncing again. `LibraryEntry.AudioAdded` marks such songs.
- A missing audio file is a warning on the song, which then runs on its timer again.

## Listening: `AudioAligner`

For a chart and a recording that play the same arrangement in the same order, starting anywhere and drifting in
tempo. Four steps (`src/RiffRind.Game/Sync`):

1. **Features** (`AudioFeatures`, every 10 ms, 85–93 ms Hann window): per semitone A1–C7, the level from the
   spectrum's interpolated peaks (which notes sound; below about 200 Hz a bin is wider than a semitone, so bin centres
   name the wrong note) and from the bins (steadier, for what rises). Chroma is the peak levels folded to twelve
   classes. Onsets are each semitone's rise less 1.5 × the frame's average rise: a drum hit raises them all.
2. **Roughly**: dynamic time warping of the chart's chroma (notes ringing for their sustain) against the
   recording's at 0.1 s frames, steps (1,1), (2,1), (1,2), free start and end in the recording, quiet padded on both
   sides. Tried at the chart's pitch, then ±1 and ±2 semitones; a cost well under "the chart against silence" ends
   the search. Smoothed with a local line over ±5 s. Good to about ±0.15 s.
3. **Bar by bar**: rock repeats every beat or half beat, so notes start where the chart says *almost as well half a
   beat off* (measured: the evidence half a beat away is often within 10 %). What decides is that the tempo doesn't
   jump: every bar takes an offset within ±0.4 s, and a chain of offsets scores the onsets its bars hear (each
   onset's own harmonics rising) less 100 × the square of every bar-to-bar tempo change.
4. **Exactly**: every onset looks ±80 ms around that; then one point per bar from a robust local line, and bars on
   a straight line with their neighbours are dropped (8 ms tolerance).

The result carries two figures, and counts as found when both hold:

- `Fit` ≥ 0.25: how much better the chart fits the recording than silence in step 2.
- `Contrast` ≥ 1.25: notes starting where the map says, against 0.11–0.17 s beside it.

### Measured

`tools/RiffRind.Sync`, Release, on "Rock You Like a Hurricane" (Rocksmith CDLC, 266 s, 4 parts, 4986 notes; its own
audio, so the chart's times are the truth). `--flatten` puts the chart on a constant 125.2 BPM first, which is what
a tab of the song would be (the recording's beats wander):

| Chart given | \|error\| median | 90 % | 99 % | worst |
|---|---|---|---|---|
| as it is | 13 ms | 35 ms | 164 ms | 192 ms |
| flattened | 16 ms | 78 ms | 175 ms | 205 ms |
| flattened, 7.3 s later, 4 % slower | 14 ms | 74 ms | 298 ms | 421 ms |
| flattened, 4 s earlier, 5 % faster | 14 ms | 46 ms | 201 ms | 255 ms |

The median error is within ±2 ms in all four (after taking off 22 ms: the harmonics keep rising after the attack,
and the attack itself goes with the broadband part). The tails are the last half minute (the outro) in two of the
four, and bars with few notes. Features take 1.5 s, the rest 0.7 s (3 s when other pitches have to be tried); several times that in a Debug build.

Right and wrong recordings:

| Chart | Recording | Fit | Contrast | Says |
|---|---|---|---|---|
| Hurricane (1984) | its own audio | 0.45 | 1.74 | found |
| Hurricane (1984) | the 2011 re-recording (MP3) | 0.47 | 1.79 | found, a semitone lower, starts 13.5 s earlier |
| Wanted Dead or Alive (GP4) | Wind of Change | 0.20 | 1.05 | not sure |
| Wanted Dead or Alive (GP4) | Hurricane 2011 | 0.00 | 1.08 | not sure |
| Hurricane | Wind of Change | 0.06 | 1.07 | not sure |
| Hurricane | Sweet Child o' Mine | 0.00 | 1.10 | not sure |

What it took to get there (each found by measuring, not guessing): bin centres named the wrong low notes (the
chart's B was heard as A♯ and C: chroma matched no better than chance); twelve pitch classes with drums in them made
half a beat off look as good as on the beat; a contrast alone accepted another song on clean synthetic audio.

## MP3 and M4A

`RiffRind.Formats.Mp3` (NLayer 3.0.1, MIT). NLayer seeks by MP3 frames: a seek landed up to 1008 samples (23 ms)
from where it was asked to (measured with `tools/RiffRind.Sync --seek-check`), and its reported position was off by
a frame in two of five seeks. So `Mp3Reader` decodes the whole file when it opens (1.3 s for 4:15) and keeps 16-bit
samples (about 10 MB a minute); seeking is exact.

`RiffRind.Formats.Aac` (SharpJaad 0.2.0, MIT: a C# port of JAAD, AAC-LC and HE-AAC with its MP4 demultiplexer):
`.m4a` files, decoded whole the same way (1.7 s for 5:07). Added when the user's music turned out to be M4A
(2026-11-19); "Wanted Dead or Alive" as a Guitar Pro 4 tab against that recording: fit 0.60, contrast 1.58, the
chart 4.1–5.0 s into the recording.

## Pieces

| Where | What |
|---|---|
| `RiffRind.Songs/Sync` | `SyncMap`, `SongRetimer`, `AddedAudio` + `AddedAudioFile` (the file next to the chart) |
| `RiffRind.Songs/Library/SongLibrary.cs` | applies added music on import, `OpenChart`, `Reimport`, `LibraryEntry.AudioAdded` |
| `RiffRind.Formats.Mp3`, `RiffRind.Formats.Aac` | `Mp3Reader`, `M4aReader` |
| `RiffRind.Game/Sync` | `AudioFeatures`, `AudioAligner` |
| `RiffRind.Game/Playback` | `ClickOverlay` + `ClickPlan` (a metronome over audio, moved while it plays), `SongAudioDecoder.ReadMono`, `SongSession.StartAudio` |
| `RiffRind.AppCore/SongSyncEditor.cs` | the work without a screen: file search, playing, sync points, moves by scope (`SyncScope`), listening, saving |
| `RiffRind.App/Screens/SongSyncScreen.cs` | the screen (`--screen sync`: the last song's): the game's views at the synced time, the draggable waveform (`Ui.DragArea`) |
| `tools/RiffRind.Sync` | measures the aligner; `--export-xml` writes a chart without audio to try the screen on |

## Tests

- `Songs.Tests/SyncTests`: the map (identity, shift, stretches, never backwards), retiming every time of a song,
  the file next to the chart (relative paths, removal, unreadable), the library (a scan notices it, cache,
  `OpenChart`, a missing audio file, `Reimport`).
- `Songs.Tests/AudioTests`: an MP3 and an M4A decode and seek to the exact frame; what isn't one is rejected.
- `Game.Tests/SyncTests`: clicks at their times whatever the block size; the aligner on a synthesized tab
  (later + slower, a tempo change, a semitone down, another song refused).
- `AppCore.Tests/SongSyncEditorTests`: file search order, sync points bar by bar, moves by scope (everything, from a
  bar on, one bar; what must stay stays; a move that would run backwards is refused), reading → saving → opening
  again → removing.

## Checked here

In a scratch home folder (copies of the configuration and songs), with the audio running: a tab-like Hurricane
without audio (`--flatten --export-xml`) → Add music → the picker lists the 2011 MP3 first → listening gives 52 sync
points and "a semitone lower" → saved next to the chart → the song list shows it with audio → it plays on the
highway. A bar moved by scripted keys got its sync point. Screenshots only: nobody listened.

## To verify (by ear)

[The shell checklist](../work/milestones/shell-checklist.md), section 7.

## Open

- The outro can be off after listening (see the tails above): moving one bar there fixes it.
- A recording with another structure than the chart (a longer solo, a missing verse, a live intro inside the song)
  isn't handled: the aligner assumes the same order. By hand, sync points can only stretch, not skip.
- FLAC and Opus aren't read (no permissive managed decoders chosen yet).
- Sync points sit on bars. A chart without a beat grid gets a "bar" every two seconds.
- The audio a Rocksmith XML folder picks up by itself (`.ogg`/`.wav` next to it) counts as the chart's own: it
  can't be synced here unless it is added through this screen.
- The guitar presses no buttons on the sync screen (it plays along there).
