# RiffRind — Plan & Milestones

Status: **agreed plan** (2026-11-15). M0 (repo + spikes S1/S2/S6) merged 2026-11-16. M1 (pass-through) and M2 (tuner) merged 2026-11-16, see [M1-passthrough.md](../work/milestones/M1-passthrough.md) and [M2-tuner.md](../work/milestones/M2-tuner.md).

## 1. Decisions so far

| Topic | Decision | Consequence |
|---|---|---|
| Input hardware | Rocksmith Real Tone Cable first, any interface later | 48 kHz / 16-bit mono USB class device. Input and output are **different devices with different clocks**, so drift compensation is mandatory |
| Output | Separate wired or wireless speaker (user's own setup: radio link) | We can only control latency up to the output device. Wireless output latency is measured and compensated in gameplay, not in the amp path |
| Platforms | Linux, Windows, macOS | Three audio backends behind one abstraction |
| Runtime | .NET 11 (from 2026-12-12; .NET 10 before), **CoreCLR (JIT + ReadyToRun)**, not full NativeAOT | Needed so C# effect plugins can load at runtime. The DSP core may still become native/AOT if spike S1 says so |
| DSP placement | **Isolated NativeAOT engine library** (option B), decided by S1 | [ADR 0001](adr/0001-isolated-nativeaot-audio-engine.md). The same engine source also runs in-process for development |
| UI / rendering | Custom: SDL3 + OpenGL 3.3 + own renderer (S5, ADR 0010) | The app's own UI layer on it (`RiffRind.Ui`, ADR 0012). Dear ImGui was the developer UI from M1 ([ADR 0003](adr/0003-dev-ui-silk-imgui.md)) until P1, when the developer window was removed |
| Effect API | C# plugins (AssemblyLoadContext, hot reload) | Plugins run on the audio thread, so the SDK must make zero allocation easy and detectable |
| Songs | Import Rocksmith CDLC (PSARC), Guitar Pro / MusicXML, RB3 Pro Guitar MIDI | Everything normalizes into one in-memory song model; an on-disk native format is deferred |
| Instruments | 6-string, 7/8-string, bass 4/5-string, left-handed views | String count and tuning are data, never constants. Pitch detection must go down to ~31 Hz (low B on bass) |
| License | MIT until 2026-12-12, then **GPL-3.0-or-later with a plugin exception** (`PLUGIN-EXCEPTION.md`; `RiffRind.Sdk`, the template and the samples stay MIT; CheeseHub D9). Only permissive deps (MIT/BSD/Apache/zlib/MPL); fonts may be SIL OFL (decided 2026-11-16); art and icons may be CC0 or CC-BY with credits (decided 2026-12-08) | GPL projects (Guitarix, RocksmithToolkitLib, Rubber Band, aubio) are used as **reference only** |
| Latency target | ≤ 10 ms round trip, excluding the output device's own latency | 64–128 frame buffers at 48 kHz |
| Linux backend | **Native PipeWire `pw_filter`**, JACK API as fallback, decided by S2 | [ADR 0002](adr/0002-linux-backend-pipewire.md) |
| Workflow | One branch per milestone, merged after the user verifies it | Commits on the milestone branch |
| Hosting | `github.com/CheeseSolutions/RiffRind` (from 2026-12-12; Codeberg archived) | GitHub Actions, the CheeseHub reusable workflows |
| macOS | No test hardware | CoreAudio backend is stubbed (compiles, not verified) until hardware or CI is available |
| Rocksmith keys | **Users provide them** (key file / settings) | No decryption keys in the repo |
| Native plugins | CLAP + VST3 hosting wanted, after the C# plugin API | Milestone M6b |

## 2. Findings from this machine

- Fedora 44, kernel 7.2 `PREEMPT_DYNAMIC`, PipeWire 1.6.10 with JACK compatibility (`pw-jack`) installed. Ryzen 9 5900X.
- .NET SDK 10.0.113 and 11.0 RC3 are installed. g++ and cmake are available; Rust is not.
- `ulimit -r` is 0 and the user is not in an `audio`/`realtime` group. PipeWire raises its own threads to real-time priority through RTKit, which is the reason to run our callback **on PipeWire's thread** instead of creating our own.
- The default sink is HDMI and the headset is wireless. Both add latency. For milestone verification we should measure latency on a wired path at least once, so we know our own contribution.
- No Real Tone Cable is plugged in yet. It's needed from M1 onward.

## 3. Architecture (proposed)

```
┌──────────────────────────── RiffRind process (CoreCLR) ─────────────────────────────┐
│                                                                                      │
│  UI / Game thread(s)              Control plane                Audio RT thread       │
│  ┌──────────────┐   commands   ┌──────────────────┐  lock-free  ┌──────────────────┐ │
│  │ Renderer     │ ───────────▶ │ Engine API       │ ──SPSC────▶ │ Graph executor   │ │
│  │ ImGui/game UI│ ◀─────────── │ (build graphs,   │ ◀──SPSC──── │ inputs → chains  │ │
│  │ Song/Gameplay│   meters,    │  swap atomically)│  analysis   │ → mix → outputs  │ │
│  └──────────────┘   detection  └──────────────────┘   frames    └────────┬─────────┘ │
│         ▲                                                                │ copy      │
│         │ note events          ┌──────────────────┐   ring buffer        ▼           │
│         └───────────────────── │ Analysis thread  │ ◀────────────── raw input taps   │
│                                │ tuner, detection │                                  │
│                                └──────────────────┘                                  │
│  Backends: PipeWire (Linux) · WASAPI excl. + ASIO (Windows) · CoreAudio (macOS)      │
└──────────────────────────────────────────────────────────────────────────────────────┘
```

Principles:
1. **The audio thread never allocates, locks, logs, or does I/O.** Graph changes are built on the control thread and swapped in atomically. Old graphs are released off-thread.
2. **Analysis is off the audio thread.** The audio thread only copies raw input into a lock-free ring buffer. Tuner and note detection read from it with their own (larger) windows. Detection latency of 20–60 ms is fine because scoring compensates for it. Amp latency must stay minimal.
3. **N inputs from day one** (multiplayer). Each input device gets its own adaptive resampler that locks it to the output (master) clock, with a PI controller on ring-buffer fill.
   - Linux: PipeWire already does this for follower devices, so we get it for free.
   - Windows/macOS: we implement it ourselves (or use a CoreAudio aggregate device with drift correction).
4. **Instrument = data**: string count, tuning, and scale length live in a profile. Views and detection read the profile.

### The GC question (why spike S1 exists)
A CoreCLR GC suspends **every thread running managed code**, including an audio callback that allocates nothing, because a GC triggered by the UI or game can stop it. Gen0 pauses with a small, well-behaved heap are usually under 1 ms, but at 64 frames / 48 kHz the whole budget is 1.33 ms. Options, in order of preference:
- **A. All managed, tuned.** Zero-alloc everywhere hot, concurrent workstation GC, `SustainedLowLatency` during play, a large gen0 budget (`GCgen0size`) so GCs are rare, and an allocation-free render loop.
- **B. Isolated NativeAOT engine library.** A NativeAOT `.so`/`.dll` loaded by the CoreCLR app has **its own runtime and GC**. If the engine never allocates, its GC never runs, and the host's GC can't suspend its threads. We keep C# without the host's GC pauses. C# user plugins would still run in the host runtime, so they keep the risk; we document that and isolate them on a sub-graph.
- **C. Native C++ core** behind a C ABI. Most robust, but means a second language, and C# plugins carry the same caveat as in B.

S1 measures A under deliberate GC stress before we commit.

**Outcome (S1):** A fails. A 10 MB/s game-like allocation rate already causes about 7 xruns a minute, and GC tuning makes it worse. B had 0 xruns at 128 and 64 frames with the host GC paused 37 % of the time. → **B**, see [ADR 0001](adr/0001-isolated-nativeaot-audio-engine.md) and [the S1 report](spikes/S1-gc-stress.md).

## 4. Technology shortlist (all permissive)

| Need | Candidate | License | Notes |
|---|---|---|---|
| Linux audio | libpipewire via P/Invoke (or the JACK API through `pw-jack`) | MIT | PipeWire handles device drift and RT scheduling. JACK API is simpler to bind; native PipeWire is more flexible. S2 decides |
| Windows audio | WASAPI exclusive/event (COM interop) + ASIO via our own COM vtable binding | — | Don't use the Steinberg ASIO SDK (GPLv3/proprietary). NAudio's MIT ASIO wrapper shows the clean approach |
| macOS audio | CoreAudio AUHAL via P/Invoke | — | Needs Mac hardware to test |
| Cross-platform fallback | miniaudio | MIT-0 / public domain | Useful as an early fallback and a comparison baseline. No ASIO |
| Amp modeling | Neural Amp Modeler (NAM) — port the inference to C# with SIMD, or bind NeuralAmpModelerCore | MIT | Thousands of free captures on TONE3000. CPU cost of WaveNet models is the risk (spike S3) |
| Alt. amp models | RTNeural / AIDA-X LSTM models | BSD-3 | Lighter models |
| Cabinet | Own partitioned FFT convolution (uniform, low-latency head block) | — | Standard IR WAVs |
| Classic effects | Own: RBJ biquads, gate, compressor, oversampled waveshapers, delay, chorus/flanger/phaser, Freeverb-style reverb, wah | — | Freeverb is public domain |
| Time-stretch (slow-down practice) | Signalsmith Stretch | MIT | Rubber Band is GPL and SoundTouch is LGPL, so we avoid both |
| Monophonic pitch (tuner) | MPM (McLeod) / YIN, own impl | — | Strobe-accurate (±0.1 cent) display |
| Polyphonic / notes | Score-informed matching (CQT/chroma + harmonic templates), onset detection (SuperFlux), optional Spotify Basic Pitch via ONNX Runtime | Apache-2.0 / MIT | See §6 |
| Windowing/GPU | SDL3 via ppy.SDL3-CS; OpenGL 3.3 core via Silk.NET.OpenGL bindings | MIT / zlib | Decided by S5 (ADR 0010) |
| Text | FontStashSharp / StbTrueTypeSharp | zlib / public domain | |
| PSARC / SNG / Rocksmith XML | Own reader; Rocksmith2014.NET (iminashi, MIT) as reference | — | Decided in M7 (ADR 0009) |
| Wwise `.wem` audio | Own C# port of ww2ogg + its codebook library; NVorbis for decoding | BSD-3 / MIT | No revorb needed: the port writes granules |
| MP3 audio (music the player adds to a chart) | NLayer | MIT | Decoded whole: frame-wise seeking is up to 23 ms off (ADR 0015) |
| M4A / AAC audio (the same) | SharpJaad + SharpJaad.AAC | MIT | A C# port of JAAD; decoded whole |
| Guitar Pro 3–7, MusicXML | alphaTab 1.9 (NuGet, unmodified) | MPL-2.0 | .NET build is published (M7) |
| RB3 Pro Guitar MIDI | Own MIDI parser (`Formats.Midi`) + C3 documentation | — | YARG.Core not used |
| MIDI files (keyboard parts) | Own MIDI parser (`Formats.Midi`) | — | [keyboard.md](keyboard.md) |
| Source separation (remove guitar from backing) | Demucs / HT-Demucs via ONNX | MIT | Offline processing, late milestone |
| Evaluation data | GuitarSet (hexaphonic, per-string annotations) | CC BY 4.0 | Ground truth for detection, including string ID |

## 5. Song content: legal note
- We ship **no** copyrighted songs. Users import files they own.
- Rocksmith PSARC/SNG decryption uses keys that are public, and MIT tools already embed them. **Decision:** we do not ship them. The user provides a key file in settings, and the importer explains what is missing if it's absent.
- Guitar Pro files have no audio. Options: synthesize backing (SoundFont, later), or a "sync to my audio file" tool (tempo-map alignment with beat tracking). Deferred to the song milestones.
  - Done in P1 (2026-11-19): the player adds the recording and the chart is synced to it, by listening (the chart's notes against the recording, not beat tracking) and by hand. See `docs/song-audio.md`, ADR 0015.

## 6. Note & technique detection (highest-risk area)
We **always know what the player should play**, so detection becomes *verification* instead of transcription. That is much easier and more robust.

| Target | Approach | Difficulty |
|---|---|---|
| Single notes, pitch | Onset (spectral flux) + MPM/YIN on the expected pitch neighbourhood | Low |
| Chords | Harmonic-template salience in CQT for the expected notes, plus a check for strong unexpected notes | Medium |
| Sustain | Track the expected partial's energy until the note's end | Low–Med |
| Bends / vibrato / slides | Continuous f0 tracking compared to the target pitch curve | Medium |
| Palm mute | Faster decay, reduced high-partial energy, compared against the player's own calibrated open notes | Medium |
| Fret-hand mutes / dead notes | Noisy onset with no stable pitch | Medium |
| Harmonics (natural/pinch) | Missing lower partials relative to the fretted note | Medium |
| **Which string** | The same pitch on different strings differs in inharmonicity and spectral envelope (Barbancho; Abeßer et al.). Mono DI signal → **probabilistic**, needs per-player calibration | **High** — may ship as "lenient" by default |
| Hammer-on / pull-off | Onset without a pick transient (weak attack) | High |

Detection latency budget: up to about 60 ms, compensated by the scoring window. A short calibration run per player/guitar (play each open string, then a few fretted notes) builds templates. **Spike S4** prototypes this offline on GuitarSet and on our own recordings before any game code exists.

## 7. Spikes (before / alongside M1)

| ID | Question | Deliverable | Exit criterion |
|---|---|---|---|
| **S1** | Can a managed callback hold 64–128 frame buffers under GC stress? | C# pass-through on PipeWire/JACK, with a stress mode (UI-thread allocation storm, forced gen0/gen1/gen2) and an xrun counter plus callback-duration histogram | Zero xruns at 128 frames over 30 min of stress → option A. Otherwise test B, then C |
| **S2** | PipeWire native vs JACK API vs miniaudio on Linux: latency, drift handling with Real Tone Cable + separate output | Tiny probe for each | Pick the Linux backend |
| **S3** | Can NAM WaveNet "standard" models run in C# with Vector256 at 48 kHz/64 frames using ≤ 15 % of one core? Is FFT convolution with a 64-sample head fast enough? | Benchmark (BenchmarkDotNet) + bit-exactness against NAM reference output | Port to C#, or bind native NAM. *Done 2026-11-16: port to C#. NAM standard uses 6.1 % of one core and matches the reference to −118 dB; a 200 ms IR uses 0.28 %. The engine needs x86-64-v3 (ADR 0006). See `docs/spikes/S3-nam-cpu.md`* |
| **S4** | Score-informed detection feasibility | Offline notebook-style console tool: feed audio + expected notes → per-note hit/miss/pitch error; evaluate on GuitarSet | ≥ 95 % single-note, ≥ 85 % chord verification. String ID accuracy measured (informational) *Done 2026-11-16, accepted by the user: on held-out GuitarSet players, 96.3 % single-note and 93.5 % chord-note verification (balanced); string ID 87.7 % with per-player calibration. Weak point: a re-strike vs. a ringing note at high hit rates. M9 defaults to the lenient level (user's choice). See `docs/spikes/S4-detection.md`* |
| **S5** | Silk.NET vs SDL3 for windowing + GPU + ImGui + text, on all 3 OSes | Window drawing a scrolling 3D highway + ImGui + text at monitor refresh with zero GC allocations per frame | Pick the rendering stack *Done 2026-11-16: SDL3 + OpenGL 3.3, see `docs/spikes/S5-rendering.md` and ADR 0010* |
| **S6** | Latency measurement method (no loopback cable available) | (a) **Acoustic differential:** the ATR2100x mic hears both the unamplified pluck of the strings and the amplified sound from the speaker, in one recording on one clock. The gap is the guitar→speaker latency (minus ~3 ms per metre of mic–speaker distance), with no mic latency involved. (b) Software report: buffer sizes + backend-reported latencies (PipeWire node latency, WASAPI/ASIO reported latency), logged in-app | The two methods agree within ~2 ms. A trustworthy number for every milestone from M1 on |

S5 must also check smooth interactive resizing on Wayland (KDE). Silk.NET's GLFW blocks in a vsynced swap while KWin resizes the window, so the dev UI turns vsync off on Wayland and paces frames by sleeping (found 2026-11-16). Forcing GLFW onto XWayland crashed. (S5: resizing was smooth with vsync on both backends in the spike's own loop.)

S1, S2 and S6 block M1. S3 blocks M5, S4 blocks the gameplay milestones, and S5 blocks the renderer. S4 can run in parallel with M1–M5.

## 8. Milestones

Phase 1 — **guitarist's audio stack**

| M | Name | Scope | Verification (by you) |
|---|---|---|---|
| M0 | Repo & spikes | Solution layout, CI (build + tests on 3 OSes via GitHub Actions if hosted), S1/S2/S6 | Spike reports with numbers |
| M1 | Pass-through | Audio engine core, backend abstraction, Linux backend, device/buffer selection, input gain, meters, xrun counter, minimal ImGui window, settings persistence | Plug in the Real Tone Cable, hear the clean guitar, measured round trip ≤ 10 ms (wired) |
| M2 | Tuner | MPM/YIN tuner on the analysis thread, strobe + needle views, tuning presets (standard, drop, open, half-step down, 7/8-string, bass 4/5) + custom tunings, reference A=440 adjustable | Tune by ear with RiffRind, cross-check with another tuner (±1 cent) |
| M3 | Cross-platform audio | WASAPI exclusive + ASIO (Windows), CoreAudio stub (macOS: compiles, unverified), our own drift-compensating resampler for split-device setups, N-input engine | Pass-through + tuner work on Windows; no drift glitches over 1 h. *Merged 2026-11-16 with the Linux parts verified; Windows verification postponed (see §9c)* |
| M4 | Effects framework | Graph/chain model, lock-free param changes with smoothing, presets (JSON), built-in effects: gate, compressor, EQ, overdrive/distortion/fuzz (oversampled), chorus, phaser, flanger, delay, reverb, wah, volume/expression | Build a pedalboard in UI, save/load presets, no clicks when tweaking. *Merged 2026-11-16, verified by the user* |
| M5 | Amp & cab | NAM model loading (.nam), IR loader (WAV), amp/cab blocks, tone presets, CPU meter | Load a TONE3000 capture + IR, sound matches the NAM reference plugin |
| M5b | Recording | Record the clean DI input, the processed output, or both, **sample-aligned** in one take (WAV, later FLAC). Written by a host thread from engine taps, never on the audio thread. The DI track enables re-amping later: play it back through a different tone chain | Record a take with both tracks, load them in a DAW, they line up to the sample and match what was heard |
| M6 | Plugin API | `RiffRind.Sdk` NuGet: effect interface, parameter declaration, zero-alloc analyzer (Roslyn), hot reload via collectible ALC, sample plugin + template | Write a plugin, drop it in a folder, use it live, edit + reload without restarting. *Merged 2026-11-16, verified by the user: isolated (+1 buffer, default) or inline per block, see ADR 0007 and `work/milestones/M6-plugins.md`* |
| M6b | Native plugin hosting | CLAP and VST3 effect hosting (both SDKs MIT), plugin scanning, plugin GUI windows (embedded or floating), state saved in presets. Can be reordered after Phase 2 starts | Load a free CLAP and a VST3 plugin into the chain, save + restore a preset. *Merged 2026-11-16, verified by the user with real plugins: in-engine, no added latency, see ADR 0008 and `work/milestones/M6b-native-plugins.md`* |

Phase 2 — **learning & gameplay** (each one is scoped again in more detail when we get there)

| M | Name | Scope |
|---|---|---|
| M7 | Song model & importers | Normalized song model (tracks, tempo map, sections, notes with techniques, chords, fingerings, tunings), importers: PSARC/SNG (+ audio decode), Guitar Pro (alphaTab), MusicXML, RB3 MIDI; song library/scanner. *Merged 2026-11-16, verified by the user (real CDLC with audio, Guitar Pro 4), see ADR 0009 and `work/milestones/M7-songs.md`* |
| M8 | Renderer & views | Own renderer (from S5), standard notation-free tab view, "technical" tab, 3D highway, left-handed + string-count aware, view settings; audio playback synced to the chart with A/V latency calibration. *Song audio is mixed inside the engine (one clock with the guitar; decided 2026-11-16). Merged 2026-11-16, verified by the user, see `work/milestones/M8-renderer.md`* |
| M9 | Detection engine | Productionize S4: calibration flow, note/chord/sustain/bend/mute/harmonic verification, string ID as an optional strictness level. *Merged 2026-11-17, verified by the user (live feedback, calibration, a full technique-tour take). String ID and chord-hold tuning moved to later, see `work/milestones/M9-detection.md`. Next: plan the real application (app shell and user flow) in a separate session.* |
| A1–A7, P1 | App shell | The real application's shell, planned 2026-11-18 ([ADR 0012](adr/0012-app-shell.md)), before M10. See the table below |
| M10 | Play mode | Scoring, accuracy feedback, streaks, per-section stats, difficulty levels (notes filtered per difficulty). *M9 shows hits/misses (highway bursts, tab colours, streak HUD) but the user finds them "not super outstanding": the hit/miss visuals need a real design pass here.* |
| M11 | Learning | Exercises (chords, scales, riffs as data, easy to author), riff repeater with time-stretch (Signalsmith) and auto speed-up on accuracy, progression tracking. *Replaced by Learn (planned 2026-11-28 with the user, milestones L1–L6 in [learn.md](learn.md), ADR 0018); the riff repeater and speed-up already came with F1.* |
| M12 | Local multiplayer | N players × own input device + tone chain + arrangement, split-screen views |
| M13 | Extras | Native song format + charting editor, backing-track separation (Demucs), online / mixed multiplayer |

### App shell milestones (before M10)

| A | Name | Scope | Verification (by you) |
|---|---|---|---|
| A1 | Application layer | `RiffRind.AppCore` (paths, machine settings and player profiles, engine session, tones, songs); settings split + migration; the dev UI re-hosted on it. *Merged 2026-11-19, checked by the user, see [A1-app-core.md](../work/milestones/A1-app-core.md)* | The dev app behaves as before; old settings are migrated |
| A2 | Render boundary + UI layer | No Silk.NET or SDL types outside `RiffRind.Render`; `RiffRind.Ui` (immediate mode, focus, nine widgets, theme, string table) with a widget gallery. *Merged 2026-11-19, checked by the user, see [A2-render-ui.md](../work/milestones/A2-render-ui.md)* | The gallery works with keyboard only and with mouse only |
| A3 | Shell | App loop, screen stack, main menu, song list, play + pause, settings, debug overlay (F1), toasts for failures. *Merged 2026-11-19, checked by the user, see [A3-shell.md](../work/milestones/A3-shell.md)* | Start → pick a song → play → pause → back, without the overlay |
| A4 | Guitar navigation | Open strings as buttons (highest = confirm, lowest = back, between = up/down, left/right with ≥ 6 strings), hints on screen. *Merged 2026-11-19, see [A4-guitar-nav.md](../work/milestones/A4-guitar-nav.md) and ADR 0013* | The A3 path with the guitar only; few false triggers while noodling |
| A5 | First run | Setup flow: devices → latency calibration → guitar calibration (skippable) → Rocksmith keys and song folders. *Merged 2026-11-19, see [A5-first-run.md](../work/milestones/A5-first-run.md)* | From a fresh configuration folder to playing a song |
| A6 | Song tones | Tone names of a chart mapped to presets, switched at the chart's tone changes; click-free chain switch in the engine. *Merged 2026-11-19, see [A6-song-tones.md](../work/milestones/A6-song-tones.md) and ADR 0014* | A CDLC with tone changes switches without clicks |
| A7 | Player's screens | Tone (the pedalboard), tuner, recording, guitars, latency and song folders in the app's own UI, so a player never needs the developer tools. Added at the user's request after A6. *Merged 2026-11-19, see [A7-player-screens.md](../work/milestones/A7-player-screens.md)* | Everything a player does, without F1 |
| P1 | Polish | From a shell to a usable app, before M10 (user's decision, 2026-11-19). Started on `p1-polish`: a symbols font (Noto Sans Math, OFL) for arrows, ♭ ♯ and shapes; the developer Pedalboard and Tuner tabs are gone; then the whole developer window (F1) and Dear ImGui, with what only it could do moved into the screens (ADR 0012 amendment, [P1-polish.md](../work/milestones/P1-polish.md)). The rest of the list comes from the user's use of the app | The user's list is done |
| F1 | User flows | The application restructured around the user's flows ([flows.md](flows.md), [ADR 0016](adr/0016-gears-profiles-seats.md)): gears, profiles, seats, the tone library, split screen, practice (sections + speed), the tuner before songs. Branch `f1-flows`, started 2026-11-19. Takes over M12's split screen and the riff repeater's time-stretch from M11 (our own phase vocoder, not Signalsmith) | The flows of flows.md with one and with two guitars |

Afterwards: M10, then a packaging milestone that includes the Windows verification (§9c).

Risks noted in the plan:
- An open string and a fretted note of the same pitch can't be told apart reliably (string ID 87.7 %, S4), so guitar navigation treats pitches as buttons; fallback: strum to confirm.
- A tone switch builds a chain on the control thread (files); A6 measures it with a NAM model.
- Pausing with the hands on the guitar has no gesture yet (keyboard in v1).

## 9. Repo layout

Responsibilities and dependencies: ADR 0011.
```
riffrind/
  docs/                 plan, spike reports, ADRs (one per big decision)
  src/                  (flat on disk; RiffRind.slnx groups them: Audio, Music, Formats, App)
    RiffRind.Music/            notes, theory, instruments; Guitar/: tunings, fingerings, shapes
    RiffRind.Songs/            song model (ADR 0009), library, added music; Guitar/: parts on strings and frets
    RiffRind.Songs.Alignment/  a chart found in a recording
    RiffRind.Charts/           what a chart means: groups, theory, detection plan; Guitar/: fingering, hands
    RiffRind.Play/             a song being played: session, playback, judging, results, takes
    RiffRind.Synth/            a part's sound, clicks, the test chime
    RiffRind.Learn/            lessons (ADR 0018)
    RiffRind.Formats.*/        one project per file format: Wav, Nam, Vorbis, Wem, Mp3, Aac, Psarc, Rocksmith, GuitarPro, Rb3
    RiffRind.Audio.Files/      audio sources, readers, sinks, decoders
    RiffRind.Dsp/              effects, primitives, resampling, FFT/convolution, NAM model + WaveNet
    RiffRind.Audio.Engine/     the real-time engine's contract: C ABI (.Abi), IEngine, native loader, chain specs
    RiffRind.Audio.Engine.Core/  real-time kernel, chain building; .InProcess/ and .Native/ (NativeAOT) wrap it
    RiffRind.Audio.Devices/    device layer (IAudioBackend) + .PipeWire/ .Jack/ .Windows/ .CoreAudio/
    RiffRind.Audio.PluginFormats/  CLAP + VST3 inside the engine (ADR 0008)
    RiffRind.Analysis/         pitch, onset, detection, take recording
    RiffRind.Sdk/              public plugin API (+ .Sdk.Analyzers: RR0001)
    RiffRind.Plugins/          plugin host: loading, hot reload, isolated worker (ADR 0007)
    RiffRind.Render/ .Ui/ .Views/  SDL3 + OpenGL renderer, own UI layer (ADR 0012), views of a chart
    RiffRind.AppCore/          the application without a screen: settings, seats, engine session, tones, instruments
    RiffRind.App/              composition root + screens
  third_party/          CLAP and VST3 C API headers (test plugins), ww2ogg codebooks
  samples/              sample plugins, install-plugin.sh
  templates/            dotnet new riffrind-plugin
  tools/spikes/         throwaway spike code, kept for the record (S4.Detection --study is still used)
  tests/                one project per source project; Shared/: the test-only instrument (ADR 0019)
```

## 9b. Requested features (not yet scheduled in detail)

- **Recording** (requested 2026-11-16), scheduled as M5b. Impact on the architecture is small but shapes the engine API from M3 on:
  - Engine taps become **per consumer** (each reader gets its own SPSC ring) instead of one shared input tap, because the tuner, note detection and the recorder will read the same signal at the same time.
  - A tap can carry **several signals frame-aligned** (e.g. dry + wet interleaved), written in the same callback, so recorded tracks line up exactly.
  - Recording needs taps that **never drop**: larger rings (seconds), a dedicated writer thread, and a dropped-sample counter surfaced in the UI.
  - The DI recording should be the exact engine input (before gain), so re-amping reproduces the take.

- **Ghost hands** (asked for 2026-11-27): translucent hands on the highway showing fingering, shifts, picking and tapping. Built 2026-11-27/28 ([ghost-hands.md](ghost-hands.md), [ADR 0017](adr/0017-ghost-hands.md)); open: thumb, fingerstyle, slap/pop, the view with the low string at the bottom.

- **Chart fingers or the plan's** (user, 2026-12-01): a setting to let the fingering plan override a chart's own
  fingers and hand shapes (today the chart wins: [fingering.md](fingering.md), section 11). Not scheduled.

- **Other instruments** (asked for with cleanup 4; later singing and other MIDI instruments). Cleanup 4 prepared
  the code ([cleanup-4.md](../work/milestones/cleanup-4.md), [ADR 0019](adr/0019-instruments.md)). **A keyboard's first round is
  built** (2026-12-01, merged, unheard on Claude's side: [keyboard.md](keyboard.md),
  [ADR 0023](adr/0023-note-sources.md), [S8](spikes/S8-note-source.md)): the instrument, its part, a judge of key
  events, a sound in the engine (ABI 12: generated inputs and note sources), the view, a demo song, MIDI files, and
  the computer's keys as a stand-in for the device. Still needed:
  - **A MIDI device** (an `INoteDevice`; keyboard.md says what it must do), and then the key-to-sound latency end to end.
  - **In the engine**: events placed inside their block, note events to CLAP/VST3 (CLAP gets parameter events only, VST3's event list is a stub), instrument plugins (filtered out of the catalog today), pedal and controllers.
  - **The keyboard itself**: its lessons, a default tone, event takes. Hands, fingering and a Look page are built
    (2026-12-03, merged; the user saw the Little Fugue and Für Elise in play: [keyboard-hands.md](keyboard-hands.md); open there:
    the taught scale fingerings, the drawn hand's stretch, Für Elise's left hand off its keys in 17 frames).
  - **Importers** reading what they drop today (piano staves in Guitar Pro and MusicXML are read since the keyboard hands): RB3 `REAL_KEYS`, the sung pitch (Rocksmith vocals).
  - **A vocal part** (lyrics with pitch).
  - What "still assumes a guitar" is listed in [cleanup-4.md](../work/milestones/cleanup-4.md).

## 9c. Open verification (postponed by the user)

- **M3 on Windows** (postponed 2026-11-16): WASAPI exclusive and ASIO have only been compiled, unit-tested and (WASAPI, shared mode) run under Wine. Still to do on real Windows hardware: the steps in `work/milestones/M3-cross-platform.md` (pass-through, tuner, cable replug, ASIO), and the M3 exit criterion of 1 h with no drift glitches. Until then treat the Windows backends as unverified.

- **64 frames crackles when a USB full-speed input drives the graph** (found 2026-11-16, also in M3; the user chose 128 frames for now):
  - **Cause:** PipeWire makes the Rocksmith capture the graph driver (priority.driver 2100; HDMI has 696). Its audio arrives in 1 ms USB packets, so at a 1.33 ms quantum the cycle timing jitters by up to about 1 ms (the engine's end offset reaches 886 µs while the work takes 5 µs). Any output that follows it (HDMI, or the Arctis) occasionally underruns its approximately 112-frame headroom and resyncs.
  - **What sees it:** PipeWire counts these xruns (the `pw-top` ERR column, plus "follower ... resync" in the journal). Our engine doesn't, so its Glitches count stays at 0.
  - **To do:**
    1. Read PipeWire profiler xruns for the nodes we use and count them in Glitches, so the existing "switch to 128 frames" hint fires on its own.
    2. Test whether making the output the driver, or adding output-only `api.alsa.headroom` (about +1.3 ms instead of +2.7 ms), keeps 64 frames clean. Both need a WirePlumber rule, so ask the user first.
  - **Cost of 128 frames:** about +2.7 ms round trip, about 9.7 ms in total by S6. That is within the 10 ms target, but only just.

- **M6 plugins on Windows**: the isolated worker's MMCSS priority and the `WaitOnAddress` wake are unverified, along with the M3 items above.
- **M6b on Windows**: Win32 editor windows, VST3 on Windows (COM byte order, `x86_64-win` bundles) and the Windows plugin folders are unverified. macOS has no editors and no VST3 bundle entry yet.
- **M7**: real RB3 customs and MusicXML from other programs are untested. `songs.psarc` (several songs per archive) imports without audio.

## 10. Resolved questions
1. Rocksmith keys: the user provides them.
2. Hosting: GitHub + Codeberg; the user adds the remotes when needed.
3. macOS: no hardware, so the backend is a stub for now.
4. Loopback: not available, so S6 uses the acoustic differential method.
5. CLAP/VST3 hosting: yes, as M6b.
