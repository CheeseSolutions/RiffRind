# ADR 0011: Project structure: domains, formats and the engine contract

- Status: accepted (2026-11-18, merged into `main`)
- Context: the cleanup before the real application. The first eight milestones grew projects by feature: `RiffRind.Dsp` read WAV and NAM files, `RiffRind.Songs` decoded audio and played songs, `RiffRind.Audio` held the engine core and the device backends, and `RiffRind.Views` held the game logic.

## Principles

1. **A domain owns a format-agnostic model. File formats translate into it and live outside it.**
   - A significant format gets its own small project, `RiffRind.Formats.<Name>`.
   - The format depends on the domain it produces (NAM → `Dsp.Nam.NamModel`, Rocksmith → `Songs.Song`). The domain never depends on the format.
2. **Composition happens at the edge.**
   - The song library takes the formats it offers as `ISongFormat`s.
   - The engine core decides how a block's file becomes prepared data (`ChainBuilder`). Effects only receive that prepared data.
3. **Contract and implementation are separate.**
   - Hosts (the app, tools, plugins) talk to `RiffRind.Engine`: the C ABI vocabulary, `IEngine`, the native loader and shared memory types.
   - The real-time core (`RiffRind.Engine.Core`) is reached only through `RiffRind.Engine.InProcess` or the NativeAOT library.
4. **Layer only when there is a reason.** A new project needs one of these:
   - a different dependency set: NVorbis, alphaTab, the engine runtime;
   - a different consumer: the NativeAOT engine must not pull in songs or UI;
   - a real seam: a backend, a format.
   
   Small helpers stay where they are used.
5. **Namespaces follow folders, and no type is named after its namespace.** For example, `Dsp` became `SampleMath` and `Psarc` became `PsarcArchive`.

## The map

| Project | Responsibility | Depends on |
|---|---|---|
| `Music` | Pitch and theory vocabulary (`Notes`, `MusicalKey`, `Scale`, `ChordQuality`, `ChordSymbol`, `Harmony`, finders), `Instrument`; `Guitar/`: tunings, fingerings, voicings, scale shapes, the fretting hand | – |
| `Audio.Files` | Audio read forward (`IAudioSource`), decoded files (`IAudioReader`), sinks (`IAudioSink`), the decoders on offer (`AudioFormat`, `AudioDecoders`) | – |
| `Dsp` | Real-time signal processing: `Primitives/`, `Resampling/`, `Spectral/`, `Nam/` (model + WaveNet), `Effects/` (effects, catalog, runtime `Chain`), `SampleMath` | Audio.Files |
| `Songs` | Song model (`Song`, `Part`, the pitch view `PartNote`/`PartChord`), timing, `Library/` (cache, scan, `ISongFormat`), `Sync/` (music added to a chart); `Guitar/`: `GuitarPart`, `GuitarNote`, techniques, chord shapes | Music |
| `Songs.Alignment` | A chart found in a recording, offline: `AudioAligner`, `AudioFeatures` | Songs, Dsp |
| `Synth` | Audio made from a chart or for the player, offline: `PartSynth` (a part's voice; `Guitar/GuitarSynth`), `Clicks`, `ClickTrack`, `TestSound` | Songs, Dsp, Audio.Files |
| `Formats.Wav` | WAV reader/writer (an `IAudioSink`), `WavFile.ReadMono`, `WavFormat` | Audio.Files |
| `Formats.Nam` | `.nam` JSON → `NamModel` | Dsp |
| `Formats.Vorbis` | Ogg Vorbis → `IAudioReader` | Audio.Files, NVorbis |
| `Formats.Wem` | Wwise `.wem` → Ogg (ww2ogg port), `WemFormat` | Formats.Vorbis |
| `Formats.Mp3` | MP3 → `IAudioReader`, decoded whole for exact seeking (ADR 0015) | Audio.Files, NLayer |
| `Formats.Aac` | AAC in MP4 (`.m4a`) → `IAudioReader`, decoded whole (ADR 0015) | Audio.Files, SharpJaad |
| `Formats.Psarc` | PSARC archive container (TOC decryption included) | – |
| `Formats.Rocksmith` | SNG/XML → `Song`, keys, `ISongFormat`s | Songs, Formats.Psarc |
| `Formats.GuitarPro` | Guitar Pro / MusicXML / alphaTex via alphaTab | Songs, AlphaTab |
| `Formats.Midi` | Standard MIDI Files: the reader, and `.mid` files as songs with keyboard parts (`MidiImporter`) | Songs |
| `Formats.Rb3` | RB3 Pro Guitar MIDI | Songs, Formats.Midi |
| `Formats.All` | What the app and the tools read (`StandardFormats`: song formats, audio decoders); only programs reference it | every format |
| `Audio.Engine.Abi` | The engine's vocabulary (namespace `RiffRind.Audio.Engine`): ABI structs, `Monotonic`, `Futex`, the shared memory (`NativeFloatRing`, `SongStream`, plugin bridges) | – |
| `Audio.Engine` | The real-time audio engine's contract: `IEngine` and its roles (+ `EngineTap`/`EngineFeed`/`EngineSongStream`), `NativeEngine`, `ChainSpec`/`BlockSpec`, native plugin control records | Audio.Engine.Abi |
| `Audio.Devices` | Device layer: `IAudioBackend` (+ `BackendStatus`), `IAudioCallback`, `SampleCodec`, `DriftCompensator` | Audio.Engine.Abi, Dsp |
| `Audio.Devices.PipeWire` / `.Jack` / `.Windows` / `.CoreAudio` | Backends | Audio.Devices |
| `Audio.PluginFormats` | CLAP and VST3 loading inside the engine (no engine knowledge, no JSON) | – |
| `Audio.Engine.Core` | The audio-thread kernel (`EngineCore`), `EngineApi`, `ChainBuilder`, `NativeControl`, plugin/native blocks | Audio.Engine, Audio.Devices + backends, Dsp, Audio.PluginFormats, Formats.Nam, Formats.Wav |
| `Audio.Engine.InProcess` | `IEngine` over `Audio.Engine.Core` in the host process | Audio.Engine.Core |
| `Audio.Engine.Native` | NativeAOT `fb_*` exports (the library is still `riffrind_engine`) | Audio.Engine.Core |
| `Analysis` | Off-audio-thread analysis: tuner, pitch, onsets, note detection, take recording (tap consumers on one `TapLoop`; they write into sinks they are given); `Guitar/`: `GuitarProfile`, plucks, open strings, the technique meter | Music, Dsp, Audio.Engine.Abi, Audio.Files |
| `Sdk` (+ `.Analyzers`) | Public C# plugin API; stable, so it shares no types with Dsp | – |
| `Plugins` | Host side of chains (`ChainHost`): C# plugin host (ALCs, hot reload, worker), native plugin host and catalog | Sdk, Audio.Engine |
| `Charts` | What a chart means, without a screen or a clock: `Chart` (notes by time, groups, holds), `ChartTheory`, `SongKeys`, `Rhythm`, `DetectionPlan`, `ChartFactory`; `Guitar/`: `GuitarChart`, `GuitarTheory`, `Arpeggios`, `Hands/` | Songs |
| `Play` | A song being played: `SongSession`, `Playback/` (player, clocks), `PlayDetection` with `INoteJudge` (`AudioNoteJudge`), `NoteResults`, `Takes/` | Charts, Songs, Analysis, Dsp, Synth, Audio.Engine, Audio.Files, Formats.Wav |
| `Learn` | Lessons as content (ADR 0018): catalog, steps, figures, `LessonContext` + `ChartBuilder`, the song index's facts; `Guitar/`: `GuitarContext`, `GuitarChartBuilder` | Music, Songs, Charts |
| `AppCore` | The application without a screen (ADR 0012): `Settings/`, `Play/`, `Learn/`, `Tones/`, `Setup/`, `Navigation/`, `Instruments/` (the instrument table, ADR 0019), `AppHost`, `EngineSession` | Audio.Engine, Plugins, Songs, Charts, Play, Synth, Learn, Songs.Alignment, Analysis, Formats.Wav |
| `Render` | SDL3 window and input events, OpenGL behind `Renderer`, batches, `DrawList` (ADR 0012). The only project that sees SDL and Silk.NET | SDL3, Silk.NET.OpenGL, StbTrueTypeSharp |
| `Ui` | The app's own UI layer (ADR 0012): immediate-mode widgets, focus navigation, theme, string table; `Guitar/`: string palette, guitar buttons, fretboard and chord box widgets | Render |
| `Body` | A hand without an instrument or a screen: bones, joint ranges, solvers (`HandAnatomy`, `HandSolver`, `LeastSquares`) | - |
| `Views` | Views of a chart (`IChartView`; geometry only, the colours they are handed), `LyricLines`; `Guitar/`: highway, tab, neck, the hand's skin | Body, Render, Charts, Play |
| `App` | Composition root: `Screens/` (one `IScreen` per file) and `Panels/` (what several screens draw), each with a `Guitar/` folder; `InstrumentUi`; `AppWindow`; which formats are offered | everything above it |

Tests mirror the projects (`Music.Tests`, `Audio.Engine.Tests`, `Charts.Tests`, `Play.Tests`, `Views.Tests`, ...). Format tests stay in `Songs.Tests` and `Dsp.Tests`, next to the domain they produce.

## Build conventions

- `Directory.Build.props`: shared settings (net10.0, nullable, warnings as errors).
- `Directory.Packages.props`: every NuGet version (central package management). The plugin template opts out (`templates/Directory.Packages.props`), because it is instantiated outside this repository.
- `tests/Directory.Build.props`: xunit and the test settings, so test projects list only what they test.
- `NuGet.Config`: nuget.org only, for reproducible restores.
- `Directory.Build.targets`: the NativeAOT settings and the engine copy (see the amendment below).
- `IsAotCompatible` on every library linked into the NativeAOT engine (`Engine`, `Audio*`, `Dsp`, `Hosting`, `Formats.Nam`, `Formats.Wav`, `Engine.Core`): trim/AOT problems fail the normal build, not just the engine publish.

## Consequences

- The NativeAOT engine links only `Engine`, `Audio*`, `Dsp`, `Hosting`, `Formats.Nam` and `Formats.Wav`. Song formats, alphaTab and NVorbis can't leak into it.
- Effects no longer touch the file system:
  - `ChainBuilder` loads files and calls `Amp.Prepare(NamModel)` → `Amp.Model` / `Cab.Prepare(samples, rate, sampleRate)` → `Cab.Ir`;
  - the block takes the result through `Effect.SetResource`, which rejects a resource prepared for another effect. Its swap behaviour is unchanged: a dip on a live swap, and no allocation on the audio thread.
- Backends call an `IAudioCallback` instead of the static `EngineCore`. A test can drive a backend with its own callback.
- A new song format is a new project with one `ISongFormat`, added to the list in `Formats.All.StandardFormats`. Nothing else changes.
- Library errors carry a generic `Blocked` ("can be imported once the user does something": keys today) instead of `NeedsKeys`.
- Judgment calls, open to change:
  - `TakeRecorder` stays in `Analysis`: it is a tap consumer, like the tuner.
  - `RocksmithKeys.DefaultPath` stays in `Formats.Rocksmith`.
  - `Formats.GuitarPro` also reads MusicXML and alphaTex, through alphaTab.
  - `Audio` depends on `Engine` for the ABI vocabulary (`EngineConfig`, `BackendKind`, device info), so the backends and the C ABI share one set of structs.

## Amendment (2026-11-18, branch `review-cleanup`)

A review of the whole code base against this ADR. What it changed:

- **The contract is typed end to end.**
  - `IEngine.SetChain` takes a `ChainSpec`; `IEngine.NativeRequest` takes a `NativePluginRequest` and returns a `NativePluginResponse`. JSON exists only where the C ABI needs it (inside `NativeEngine`, `Exports` and `NativeControl`); ABI version 9.
  - ABI structs hold their enums (`BackendKind`, `EngineState`, `DeviceDirection`) instead of `int`. The layout is the same.
  - A tap has an owner: `IEngine.OpenTap` returns an `EngineTap` that removes the tap when disposed.
- **Principle 3 is enforced by the build.** `Engine.InProcess` references `Engine.Core` privately, so a host that references `Engine.InProcess` can't name the core's types. Tests that drive the core reference it themselves.
- **Composition at the edge has one place for chains.** `ChainHost` (in `Plugins`) turns a chain as presets store it into the engine's chain (plugin bridges, native instances) and installs it. The UI calls `Apply`; it no longer orders the hosts' `Prepare`/`Release` calls itself.
- **Unsafe code is opt-in per project** (`AllowUnsafeBlocks` in the project file): the interop and audio-path projects have it; `Music`, `Songs`, `Game`, `Views`, `Analysis`, the formats and the SDK don't.
- **`Directory.Build.targets`** holds what NativeAOT projects share (gcc as the linker on Linux, the patched ILCompiler pack) and the engine copy for programs that load it (`CopyNativeEngine`).

Left as they are, on purpose:

- The DSP's buffers stay in native memory: chains, NAM models and IRs are built inside the engine runtime whenever the player changes a tone, and their buffers as arrays (hundreds of KB, the large object heap) would add up to gen2 collections that suspend the audio thread. Native memory keeps that heap small and is freed when the old chain is disposed (ADR 0005). Amended 2026-11-27 (review): the buffers belong to one `NativeArena` per owner (`RiffRind.Dsp.Primitives`). `Fft<T>` is span-based with managed tables: they are small, and the convolver passes its native buffers to it as spans.
  Amended again 2026-11-27 (asked by the user): native memory doesn't call for pointer APIs. The arena hands out `NativeBuffer`s (a span that can live in a field), and everything between the backends and the kernels takes spans: `Effect.Run`/`Process(Span<float> left, Span<float> right)` (right empty = mono), `Chain.Process`, `Oversampler4x`, `Convolver.Process`, `WaveNet.Process`, `DelayLine.Init`, `SongStream.Mix`, `NativePlugin.Process`, `IBridgeProcessor`, and the engine cycle's body. The effects, `Chain`, `Oversampler4x` and `Convolver`'s surface are no longer `unsafe`. `rrbench effects` (every built-in effect, interleaved against the pointer build): no difference beyond noise; the stereo loops' bounds checks on `right` don't show next to the per-sample math. Pointers remain where memory comes from outside (`IAudioCallback`'s `float**` and device buffers, `SampleCodec`, shared memory: plugin bridges, rings, `SongStream`'s header; the CLAP/VST3 and `fb_*` ABIs) and inside two kernels over their own arena: `WaveNet` (frame-major SIMD over a dozen buffers per layer; its vector arithmetic is behind `Dsp.Simd`'s `IFrame`, see ADR 0006) and `Convolver.ComplexMac` (spans and refs measured 5–8 % slower with a 500 ms IR); `DelayLine` reads through its pointer because the mask, not a bounds check, keeps an index in range.
- Still open for the application plan: app policy that lives in UI classes (`Settings.ConfigDirectory`, the model/IR folders, `PresetStore`, the song folders), `LiveDetector` writing WAV takes, and `IAudioReader` living in `Dsp`. (Closed 2026-11-27, see the package 6 amendment below; the UI-class items went with ADR 0012's AppCore.)

## Amendment (2026-11-27, branch `cleanup-2`, package 5)

The engine contract, split by who needs what (`work/milestones/cleanup-2.md` §5):

- **`Engine.Abi`** holds the vocabulary: blittable structs, the clock, futexes and the shared memory types. `Audio` and `Analysis` reference only it, not the host API. Allocating a plugin bridge is internal to the engine; rings and the song stream keep public `Allocate` because tests stand in for the engine (`SongStream.Mix` stays with the layout it reads).
- **`IEngine` is the sum of roles:** `IEngineControl`, `IEngineStreams`, `IEngineChains`, `IEnginePluginBridges` and `IEngineNativePlugins`. A consumer takes the role it uses: `SongSession` and `PlayDetection` take streams, `ToneEditor` takes chains, `PluginHost` takes bridges, and `NativeHost` takes native plugins.
- **Everything shared has an owner.** `OpenFeed` → `EngineFeed` and `OpenSongStream` → `EngineSongStream` work like `OpenTap`.
- **Blocks keep their place.** A block the engine can't build (unknown type, a plugin that is missing or failed) becomes a silent `MissingBlock`, so the index in the `ChainSpec` is the index in the engine. `ToneEditor` no longer re-derives the skip rules.
- **What only the engine needs is `BlockSpec.Wiring`** (`BlockWiring`: bridge, instance, stereo). The plugin hosts set it on the copy they send. `ChainSpec.Stored()` drops it, and the tone library stores nothing else.
- **One path into the core.** `InProcessEngine` goes through `EngineApi`, like the exports. `EngineApi.LastError` (`Fail`) is the only error store.
- **Backends report, the engine decides.** `IAudioBackend.GetStatus` returns a `BackendStatus` (state, latencies, connections), and `EngineApi` merges it into `EngineStatus`. A backend no longer writes the engine's struct.

## Amendment (2026-11-27, branch `cleanup-2`, package 6)

How audio files are composed (`work/milestones/cleanup-2.md` §6):

- **`Audio.Sources`** holds `IAudioSource`/`IAudioReader` (moved out of `Dsp`), `IAudioSink` and the decoder registry (`AudioFormat`, `AudioDecoders`). A format depends on it, not on the DSP.
- **Decoders are composed at the edge, like song formats.** Each format project offers an `AudioFormat`. `Formats.All.StandardFormats` lists the song formats and decoders the app and tools offer. `AppHost` and `SongSession` are given the decoders, so Game no longer references Vorbis/Wem/MP3/AAC.
- **Analysis writes no files.** `TakeRecorder` gets a `TakePlan` (the tap and its tracks) and opens its sinks through the caller (`WavWriter.InFolder`). `LiveDetector.StartRecording` gets a sink opener. File names and folders belong to AppCore (`TakeRecording`, `AppHost.StartTake`). Both writers stop at a full sink and say so.
- **One tap-consumer loop** (`TapLoop`, internal to Analysis) runs the tuner, the detector and the recorder.
- **`Songs.Audio`** holds the offline audio made from a chart (`PartSynth`) or matched against one (`AudioAligner`). `Track.AttackPitch`/`HarmonicInterval` (Songs) are the chart facts that both detection and the synth use.

## Amendment (2026-11-27, branch `cleanup-2`, package 8)

Names and structure (`work/milestones/cleanup-2.md` §8):

- **Principle 5 applied to the UI.** `RiffRind.Ui.Ui` is `Gui` (files `Gui*.cs`).
- **App.**
  - `Screens/` holds only screens, one per file.
  - What several screens draw is in `Panels/`: `AudioSection`, `ChartViewsPanel`, `Pedalboard`, `Pickers`, `SeatsPanel`, `TunerPanel`.
  - `ShellApp` is `AppWindow`, and `Shell` (it opened folders) is `FileManager`. `ShellContext` is the screens' context and keeps its name.
- **One type per file where the file name lied.** For example, `Profile.cs` no longer holds `Tone`, `CustomTuningData` and the JSON context, and `Music/Theory.cs` is now `MusicalKey`, `ChordNamer`, `KeyFinder` and `ScaleFinder`.
- **Vocabulary.** A *player* is anyone in the session (`SettingsStore.Players`, guests included). A *seat* is a plugged-in gear with its profile. An *input* is the engine's. `SettingsStore.Player(int player)`, `ToneEditor.Input`.
- **Hosting.**
  - Format-neutral helpers have their own files: `NativePluginDescription`, `NativeLog`, `Utf8`, `HostStrings`.
  - VST3 vtable slots are named (`Slot.CreateView`).
  - The `Vst3Hosting` facade is gone.
  - The C# plugin bridges' process-wide instance table is `BridgeTable`; the engine's inline callback has no context.
  - `EngineAbi.Read` and `Utf8.Read` stay apart on purpose: neither project references the other.
- **Formats own their parsing.** Rocksmith's vocal markers are read in `Formats.Rocksmith` (`RocksmithVocals`). `Lyric` is plain data.
- **Ui draws, AppCore grades.** The section strip shows a `StripMark`, and practice decides it (`Practice.GradeOf`).
- **Narrower surface.**
  - Dsp's building blocks (filters, delay lines, oversamplers, arenas) and its effect classes are internal. The `EffectCatalog` and `Effect` are the way in.


## Amendment (2026-11-29, branch `cleanup-3`)

Where rules live (`work/milestones/cleanup-3.md`):

- **Music holds every rule about the hand and the theory that more than one place needs.**
  - `FretHand`: a finger per fret, the stretch, barres, the index finger's fret.
  - `HandReach`: how far the fingers reach, either the classic rule in frets or a real hand in millimetres on the instrument's neck (follow-up 3).
  - Named `Scale`s and `ChordQuality` kinds, with one spelling (`ChordSymbol.Name(MusicalKey)`) and one chord-tone degree rule.
  - `ChordVoicings` and `ScaleShapes` (boxes, CAGED, three per string), not lessons.

  Lessons and the game ask Music. They don't re-type scales or spell chords themselves.
- **Songs holds the chart's own facts:** `Note.BendAt`/`PreBent`, the one bend curve, `Note.FretAt`/`VibratoAt` (one slide and one vibrato, follow-up 2), `Easing` (follow-up 1), that the views, the synth, detection, the hands and the lessons read, and `Song.Steady` for songs made in code.
- **Game holds what a chart means for a hand:**
  - `Hands.RealNeck`: the real neck's size.
  - The planner's costs in one file.
  - `ChartData.Together`: the struck-together window.

  Views read the plan; they decide no hand rules.
- **AppCore runs a lesson** (`LessonSession`: steps, pass, progress, practice from a link) and lists song tone choices (`SongTones.Choices`). The App's screens draw them and word them with whole-sentence templates (`ShellContext.T(key, args)`).
- **Analysis owns the technique limits** (`TechniqueLimits`), so a verdict means the same live and after a take.
- **Dsp builds effects from shared primitives** (`ReadHead`, `OnePole`, `DcBlocker`, `Rt60`, `Allpass`, `FilterBank`), and Render's lit batches share `Lighting`.

## Amendment (2026-11-30, branch `cleanup-4`)

Names, structure and instruments ([cleanup-4.md](../../work/milestones/cleanup-4.md), [ADR 0019](0019-instruments.md)). **The map above
is rewritten with today's names**; the amendments before this one use the names of their time.

| Was | Is |
|---|---|
| `Engine`, `.Abi`, `.Core`, `.InProcess`, `.Native` | `Audio.Engine`, `.Abi`, `.Core`, `.InProcess`, `.Native` |
| `Audio`, `.PipeWire`, `.Jack`, `.Windows`, `.CoreAudio` | `Audio.Devices`, `.PipeWire`, … |
| `Audio.Sources` | `Audio.Files` |
| `Hosting` | `Audio.PluginFormats` |
| `Game` | `Charts` (what a chart means) + `Play` (a song being played) |
| `Songs.Audio` | `Synth` (with the clicks and the test chime from Game) + `Songs.Alignment` |
| `Track`, `Note`, `ChartData` | `GuitarPart` (a `Part`), `GuitarNote`, `GuitarChart` (a `Chart`) |

- **The solution has folders** (`RiffRind.slnx`): Audio (Engine, Devices, Plugins), Music, Formats, App, tests mirrored,
  tools, spikes, samples. On disk the projects stay flat under `src/`.
- **Instrument code is a `Guitar` namespace and folder inside each layer**, not a project. The common types of a layer
  never name a string or a fret.
- **Each layer has one place that asks which kind of instrument something is**, for its own concern: `ChartFactory`,
  `PartSynth`, AppCore's `Instruments`, App's `InstrumentUi`.
- **Charts no longer depends on Analysis.** The detection plan is plain data; `Play.AudioNoteJudge` turns it into what
  the detector hears.
- **Learn's row**: Music, Songs, Charts (it was missing from the map).
- **`Audio.Devices` depends on Dsp** (the drift compensator's resampler); the map says so now.
- Not reached: Views still references Play (for `NoteResults`); the plan had it on Charts only.

## Amendment (2026-12-01): a keyboard

The keyboard's first round ([keyboard.md](../keyboard.md)) follows ADR 0019: its code is in `Keyboard` namespaces
and folders next to the guitar's (`Music.Keyboard`, `Songs.Keyboard`, `Charts.Keyboard`, `Play.Keyboard`,
`Synth.Keyboard`, `Views.Keyboard`, `Ui.Keyboard`, `Learn.Keyboard`, `AppCore/Keyboard`, `App/Keyboard`,
`App/Panels/Keyboard`). What both instruments' views use moved out of `Views.Guitar` into `Views` (`NoteLook`,
`ViewColors`, `ViewTexts`, `ChartHud`, `LaneCamera`). `Dsp/Instruments` holds voices the engine plays
(ADR 0023). The window's physical keys stay in Render (`Scan`); the class that turns them into notes
(`PcKeyboard`) is the App's, because only the App sees both the window and AppCore's note devices.


## Amendment (2026-12-03): hands for a second instrument

Keyboard hands ([keyboard-hands.md](../keyboard-hands.md), [ADR 0024](0024-keyboard-hands.md)). What a hand is on
any instrument has a home without an instrument's name: `Music.HandSize`, `Charts/Hands` (`HandTiming`: the one rule
for a move's time), `RiffRind.Body` (`Arm`: the wrist against an elbow, beside the anatomy and the solvers),
`Views/Body` (`HandPlacement`, `PalmPath`, `IHandProbe`, `HandBody`). The keyboard's own: `Music.Keyboard`
(`KeyLayout` in millimetres, `KeyReach`, `KeyTouch`), `Songs.Keyboard` (fingers and the pedal on the part,
`GeneralMidi`), `Charts.Keyboard` (`KeyHands`; `Hands/`: `HandSplit`, `KeyFingeringPlanner`, `KeyHandMotion`,
`KeyFingeringReport`), `Views.Keyboard` (`KeyboardView.Hands*.cs`), `App/Screens/Keyboard` (`KeyboardLookScreen`).
`InstrumentUi.LookScreen` is where the App asks which Look page an instrument has.
