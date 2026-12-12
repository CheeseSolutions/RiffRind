# Cleanup 2: layering inside the projects

Branch `cleanup-2` (2026-11-27), asked for by the user after a review of the whole code base (API, layers,
dependencies). The review found the project-level layering sound (no UI or render references below the screens, only
`Render` sees SDL and OpenGL, the engine core is reached only through its contract) and the problems inside the
projects: game rules in the views and the screens, presentation in `Game` and `AppCore`, screens acting as the
composition root, an engine contract that had become a grab bag, hard-wired audio formats, and copies. Every
package below is one commit. Nothing here changes what the player sees or hears, except where it says so.

## 1. Bugs and quick fixes

- One rule for a typed or pasted path, `AppPaths.FromTyped` / `ExistingFile`, instead of three. The song folder field
  replaced every `~` in a path, not only a leading one; a typed model or IR that doesn't exist no longer clears the
  block's file.
- `RocksmithKeys.DefaultPath` is in the application data folder, like `AppPaths.Default` (on Windows they were two
  different folders).
- Settings → Details read the Rocksmith key file twice a second on the UI thread; now when it opens and on a full rescan.
- `SongSyncEditor.Save`: the background re-import can't fault (an import error lands in the library's errors as
  before), `UnauthorizedAccessException` is reported like an `IOException`.
- `LiveDetector.RecordingError` is volatile (it is written on the detection thread).
- Dead members removed: `PluginLibrary.DefaultFolder`, `ToneService.Auditioned`, `Ui.ActionName`, `Ui.PopupOpen`.

## 2. The views only draw

- `RiffRind.Views` no longer references `RiffRind.Ui`. The views take a `ViewOptions` (drawing terms: note speed,
  left-handed, theory labels on or off, numerals, the string colours as a function, the words they write). The
  player's `ViewSettings` (with `ViewMode` and `TheoryLabels`) moved from `Game` to `AppCore`, where profiles keep it;
  `ChartViewsPanel` (App) turns one into the other when the profile changes and splits a view between highway and
  tab. The Play screen (one per seat) and the sync screen share it instead of copying it.
- One place per rule both views follow:
  - `NoteLook`: a note's verdict, whether it is the note to play, the wrong-attack flash (0.6 s in both now; the tab
    flashed 0.5 s and lit notes that did sound);
  - `NoteMarks`: bend steps, the highway's letters, the tab's marks (one bend table; the highway's arrow version is gone);
  - `ViewColors`: marks, bends, hits, misses, wrong attacks (the copies had drifted apart slightly);
  - `Neck`: the frets of the neck and the span of an open string (shared with `HighwayCamera`);
  - `Easing`; `Note.SlideTarget` in `Songs` (the camera took the larger of the two slide targets, the views the pitched one).
- `HighwayView` is split by job: the frame and camera, the neck (`HighwayView.Neck.cs`), notes
  (`HighwayView.Notes.cs`), the words over the picture (`HighwayView.Hud.cs`). The HUD's words come from the string
  table (`view.*` keys); its unused song-info branch is gone.
- `TabMarks`: what the tab writes per onset (P.M. and let-ring spans, bends, vibrato), which slides run into the next
  note and the strings' names (spelled for the song's key, from `Music.Notes`) are worked out once per chart instead
  of while drawing.
- `NoteResults`: the wrong attack is timed on its own steady clock (`SinceWrong`) instead of a static `WallNow`; the
  notes heard in it are found once when it happens, not per note per frame; `Accuracy` and `OnTime` (35 ms) for the
  score the HUD showed; ties are counted once per chart, not on every verdict.
- `ChartData.MaxFret` is the chart's highest fret (the views apply their own minimum neck); `LyricLines` (line breaking
  for the lyrics strip) moved to `Views`.
- The Play screen updates detection before it draws, not inside a draw method.
- Checked: screenshots of the highway, highway + tab, tab and technical tab at the same song time are pixel for pixel
  the same before and after.

## 3. Screens draw, AppCore decides

- Settings that take effect by themselves: the song volume reaches the playing song and new song folders rescan the
  library wherever they were changed (`AppHost` listens to `SettingsStore.Changed`, as `EngineSession` does for levels).
- One rule per gear change: `Gear.WithInstrument` (standard tuning, tuner result forgotten) and `Gear.WithTuning`
  (a preset brings its instrument along). The Gear screen's tuning picker didn't do the latter; the tuner's did.
- Custom tunings: `MachineSettings.TuningNameTaken`, `WithCustomTuning`, `WithoutCustomTuning`; `PlaysAsTuned` for
  the song list's "in my tuning". `TuningPresets.NameOf` (Music) replaces `SongSources.TuningName`; `MarkTuned` names
  a new tuning itself.
- `ToneService.Rename` / `Delete`: a renamed tone keeps its users (gears, the default, the songs' tones).
- `ToneEditor` is the only way the screens reach the plugins: what can be added, the CLAP/VST3 editor windows and
  parameters, restarting a C# plugin, `AmpsResampled` (the 48 kHz rule). `ToneService.Chains` and
  `EngineSession.Engine` are internal; `AppHost.EditTone` and `AppHost.Detection` hand out the services that need
  the engine; `EngineSession.Mode`, `IsBackendAvailable`, `ResetStats`.
- `Practice` (AppCore): the stretch, the speed limits and steps, and the speed-up after a good round (it was in the
  Play screen). The pause menu builds its strip from it.
- `TuneUp` (AppCore) and `AppHost.TuneUpsNeeded` / `TunedUp` (the 3-cent rule, skipped tunings); the tuner's pass
  rule (4 cents held 0.3 s) is `TunerSession.Check`.
- The song's lifecycle: `AppHost.BeginPlay` / `EndPlay` (progress, song tones released, speed back, song closed,
  seats unfrozen) instead of the Play screen doing it by hand.
- `IntonationCheck` (AppCore): the 12th-fret measurement; the screen only words and draws it.
- `ToneUse.Of`: where a part uses a tone (spans, the stretch to listen to, sections, share of the notes).
- `GuitarCalibrationRun.OutOfTuneStrings` / `TooQuiet` / `TooFew`: the calibration's verdicts.
- `SongLoad`: one way to read a song off the UI thread and ask every frame whether it is there (four hand-rolled copies before).
- Checked: screenshots of play, practice, studio, songs and settings are the same as before.

## 4. Words belong to the screens

- `Problem` (AppCore): what went wrong as a kind, the technical detail (an exception's message, shown as it is), the
  file and a length. `SettingsStore.LoadProblem` / `SaveProblem`, `ProgressStore.Problem`, `ToneLibrary.Problem`,
  `ToneService.Problem` (chains, plugins, and the library's), `TakeRecording.Problem`, `SongSyncEditor.Problem`
  replace the English sentences they wrote. The app words them with `Texts.Say` (`problem.*` keys). Fixed on the way:
  a failed settings save toasted "Settings could not be saved: Could not save settings: ..."; a tone that couldn't be
  saved or deleted was never shown (the Studio shows the library's problem now); the progress file's problems show in
  Settings → Details.
- `EngineSession.Stopping` says whether the engine restarts (bool) instead of an English reason.
- Folder-open failures are toasts of the screen that opened the folder instead of being parked in a service's message.
- `ScalePhrase.Range` (`PhraseRange`: first/last/lowest/highest note, the frets, whether the hand stays) replaces the
  English `Detail`; `ViewTexts.Describe` words it ("A4 down to E3 · frets 5–8") once per chart. Chord names, numerals,
  scale and key names stay in Game: they are notation.
- `ResourceNames.Detail` is a `ResourceDetail` (gear, `CaptureKind`, author, folder); the pedalboard words it.
- The guitar calibration's findings, instrument and part-role names come from the string table (`setup.feedback.*`
  with format arguments, `instrument.*`, `role.*`) instead of literals and enum names; `Format.Clock` (Ui) for m:ss.
- Kept: Settings → Details stays technical English (its doc says so); `Ui.Strings` keeps the widgets' own keys and the
  app adds its table on top (one lookup, two owners).

## 5. The engine contract, split

- `RiffRind.Engine.Abi` (new): ABI structs, `Monotonic`, `Futex`, `NativeFloatRing`, `SongStream`, `PluginBridge`. `Audio` and `Analysis` depend on it instead of the host API.
- `IEngine` = `IEngineControl` + `IEngineStreams` + `IEngineChains` + `IEnginePluginBridges` + `IEngineNativePlugins`; consumers take their role.
- Owning handles: `EngineFeed` (`OpenFeed`, used by `PartAudition`) and `EngineSongStream` (`OpenSongStream`, used by `SongSession`), like `EngineTap`.
- Stable block positions: `MissingBlock` stands in for a block the engine can't build. The plugin hosts send a missing plugin's block without wiring instead of dropping it. `ToneEditor.EngineIndex`/`InEngine` are gone.
- `BlockSpec.Wiring` (`BlockWiring`) replaces `Bridge`/`Instance`/`Stereo`; `ChainSpec.Stored()` strips it, and `ToneLibrary.Set` stores only that.
- `InProcessEngine` only through `EngineApi`; one last-error store (`EngineApi.Fail`/`LastError`; `Exports._error` is gone).
- `IAudioBackend.GetStatus(frames, rate)` → `BackendStatus`, merged by `EngineApi.GetStatus`.
- Checked:
  - all tests
  - `rrbench effects`
  - `scripts/publish-engine.sh` (NativeAOT)
  - `RiffRind.Probe run --native` muted on the Real Tone Cable: running, input and output connected, latencies as before
  - the Windows probe under Wine (WASAPI shared): running, connected
  - **Not checked by ear.**

## 6. Audio I/O, composed

- `RiffRind.Audio.Sources` (new): `IAudioSource`, `IAudioReader` (+ `ReadAll`, `ReadMono`, one mono mixdown instead of two), `IAudioSink`, `AudioFormat`, `AudioDecoders`. `Dsp` and the format projects depend on it; the formats no longer pull in the DSP.
- Each format offers an `AudioFormat` (`WavFormat`, `VorbisFormat`, `Mp3Format`, `AacFormat`, `WemFormat`; Wem → Vorbis).
- `RiffRind.Formats.All` (new): `StandardFormats.Songs(keysPath)` and `StandardFormats.Audio`, used by the app, the Sync and Takes tools and the tests (the song format list was in three places).
- `SongAudioDecoder` is gone. `SongSession` is given the decoders (`SongSession.Decoders`, `Open(SongAudio)`), and `SongSyncEditor.AudioFormats` is what a user can pick. Game drops four format references.
- Analysis writes no files: `TakePlan.Create(mode, inputs, rate)` → tracks; `TakeRecorder(tap, plan, open, rate)`; `WavWriter.InFolder(folder, prefix, rate)` names the files; `LiveDetector.StartRecording(rate => sink)`. Takes: `AppHost.StartTake(detection)` names the file in the recording folder, and `PlayDetection.StartTake(path)` records it. `ISessionSettings.RecordingFolder` is gone. Both writers now report a full file (the detector kept quiet before) and keep the take's alignment.
- `TapLoop` (Analysis): one read/hand-on/sleep loop for the tuner, the detector and the recorder (three copies before).
- `RiffRind.Songs.Audio` (new): `PartSynth`, `AudioAligner`, `AudioFeatures`; the aligner's private `Onset` is `ChartOnset`, and Views' `TabMarks.Onset` is `MarkGroup` (both shadowed `Game.Onset`). `Track.AttackPitch`/`HarmonicInterval` moved from `DetectionPlan` to Songs. `TestSound` stays in `Game/Playback` with the other sources played through the session.
- Checked:
  - all tests, Detection.Tests included (unchanged against the baseline)
  - the NativeAOT engine publish
  - `RiffRind.Probe --native --record`: DI + Processed files named as before

## 7. One of each

- **Resamplers.** `Dsp.Resampling.SincTable` builds the polyphase windowed-sinc table for the song player (`StereoResampler`, Blackman-Harris) and the drift compensator (`DriftCompensator`, Kaiser β = 7; `Audio` now references `Dsp`). Each keeps its window and cutoff. `SincResampler` (offline, exact positions, for impulse responses) stays separate on purpose.
- **WAV.** `WavFile.ReadMono` (on `IAudioReader.ReadMono`) replaces the bench's own reader and the Takes tool's (which took the first channel). The technique tour writes through `WavWriter` (32-bit float) instead of its own 16-bit writer.
- **Notes.** The hint bar's string chips get their names from the app (`Ui.GuitarStrings` is names; `Notes.PitchClass`). `PartSynth` and `AudioFeatures` use `Notes.Frequency`/`Midi`. `ChordGuesser` keeps its own matching on purpose: it weighs noisy pitch classes from audio, while `ChordNamer` names exact frets, and merging them would change the tuner's chord names.
- **Tools.** `SongFormats.OpenAsPlayed(path, index)` (a file as the game plays it, on added music) replaces five copies in the Takes tool. `DetectionPlan.Expected` and `DetectionPlan.FollowNotes` are shared by `PlayDetection` and the tool, and so is `PlayDetection.WaitGrace` (the tool had a literal 0.15).
- **Screens.**
  - `Ui.Page` (the screens' margins, 17 copies) and `Ui.Column(maxWidth)` (the centred column).
  - `Ui.MeterOf`/`MeterOfDb` (the −60..0 dB meter, 5 copies).
  - `ClockTime` (m:ss into a span without allocating, 8 copies, `SectionStrip` too).
  - `ShellContext.TitleOf` ("Artist – Title", 3 copies).
  - `Pickers.Tuning` (the tuner's and the gear screen's tuning pickers; the gear screen still lists only its instrument's tunings).
  - The per-screen `T()` one-liners stay.
- **JSON.** The rule: what crosses the C ABI is camelCase (`ChainJson` now, like the native plugin messages). The chart's sidecar (`AddedAudio`) is camelCase because it lives next to someone else's files. The app's own files (`machine.json`, profiles, tones, progress, caches) keep .NET's defaults. **Engine ABI 11**: the chain JSON's casing and package 5's `wiring`, so a stale engine library is refused instead of misreading chains.
- Checked:
  - all tests, Detection.Tests included
  - screenshots of play, settings, songs, studio, gear and profiles: pixel-identical
  - the NativeAOT engine republished, and a native probe with every effect in the chain

## 8. Names and structure

- **`Gui`.** `RiffRind.Ui.Ui` was named after its namespace (ADR 0011 principle 5), so the screens wrote `Ui.Ui`.
- **App folders.**
  - `Screens/` has the screens, one per file (`TunerScreen.cs` held five types; `TuneUpScreen` and `TuningEditScreen` have their own files now).
  - `Panels/` has what screens share: `AudioSection`, `ChartViewsPanel`, `Pedalboard`, `Pickers`, `SeatsPanel` (was in `MainMenuScreen.cs`) and `TunerPanel`. Its namespace is `RiffRind.App.Panels`.
- **Shell names.**
  - `ShellApp` → `AppWindow` (the window and its loop).
  - `Shell` → `FileManager` (`OpenFolder`).
  - `ShellContext` stays: it is what every screen is given.
- **Files.**
  - `AppCore/Profile.cs` → `Profile`, `Tone`, `CustomTuningData`, `AppCoreJson`.
  - `Music/Theory.cs` → `MusicalKey`, `ChordNamer`, `KeyFinder`, `ScaleFinder` (with `Scale`).
  - `Ui/Theme.cs` → `Theme` (with `TextStyle`), `StringPalette`.
- **Player, seat, input.**
  - `SettingsStore.Player(k)` takes a player index (guests included), not a seat.
  - `ToneEditor.Player` was an engine input and is now `Input`.
  - `SongTones` already counted players (part k is player k's) and keeps its names.
- **Hosting.**
  - `NativePluginDescription` moved to `NativePlugin.cs`, since it is not CLAP's.
  - `NativeLog`, `Utf8` and `HostStrings` have their own files.
  - VST3's vtable indices are named constants (`Slot`), so `Com.Call(_view, Slot.OnSize, &rect)` replaces `Com.Call(_view, 10, &rect); // onSize`.
  - The `Vst3Hosting` facade is gone; `NativePlugins` calls `Vst3Module`/`Vst3Plugin` like it calls the CLAP classes.
  - `PluginHost`'s static `ByBridge` array is now `BridgeTable`, which also holds the inline callback.
  - `EngineAbi.Read` and `Utf8.Read` stay separate because the projects don't reference each other.
- **`Lyric.FromRocksmith`** → `Formats.Rocksmith.RocksmithVocals.Lyric` (with a test). The views' test builds lyrics directly.
- **Section strip.**
  - `StripBlock` carries a `StripMark` instead of a score with thresholds inside Ui.
  - `Practice.GradeOf` decides it (`FairAccuracy` 0.7, `SpeedUpAccuracy` 0.9).
- **Internal.**
  - Dsp's building blocks: `Svf`, `DelayLine`, `Halfband*`, `Oversampler4x`, `Lfo`, `Envelope`, `NativeArena`/`NativeBuffer`, `SincResampler`.
  - Dsp's effect classes: `Gate`, `Compressor`, `Wah`, `Equalizer`, `Phaser`, `Flanger`, `Reverb`.
  - `Effect.AllocNative` is `private protected`.
  - Nothing outside Dsp used them; the catalog builds the effects.
- **Already gone** (package 1): `PluginLibrary.DefaultFolder`, `Ui.ActionName`, `ToneService.Auditioned`. `EngineCore.ChainOf` and `DriftCompensator.CorrectionPpm` stay, for the tests.

