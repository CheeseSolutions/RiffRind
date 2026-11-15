# Fretbuzz — Plan & Milestones

Status: **draft for review** (2026-11-15). Nothing is implemented yet.

## 1. Decisions so far

| Topic | Decision | Consequence |
|---|---|---|
| Input hardware | Rocksmith Real Tone Cable first, any interface later | 48 kHz / 16-bit mono USB class device. Input and output are **different devices with different clocks**, so drift compensation is mandatory |
| Output | Separate wired or wireless speaker (user's own setup: radio link) | We can only control latency up to the output device. Wireless output latency is measured and compensated in gameplay, not in the amp path |
| Platforms | Linux, Windows, macOS | Three audio backends behind one abstraction |
| Runtime | .NET 10, **CoreCLR (JIT + ReadyToRun)**, not full NativeAOT | Needed so C# effect plugins can load at runtime. The DSP core may still become native/AOT if spike S1 says so |
| DSP placement | Decided by **spike S1** | See §3 |
| UI / rendering | Custom: Silk.NET or SDL3 + own renderer | Dear ImGui (ImGui.NET, MIT) for early/dev UI; the real game UI comes later |
| Effect API | C# plugins (AssemblyLoadContext, hot reload) | Plugins run on the audio thread, so the SDK must make zero allocation easy and detectable |
| Songs | Import Rocksmith CDLC (PSARC), Guitar Pro / MusicXML, RB3 Pro Guitar MIDI | Everything normalizes into one in-memory song model; an on-disk native format is deferred |
| Instruments | 6-string, 7/8-string, bass 4/5-string, left-handed views | String count and tuning are data, never constants. Pitch detection must go down to ~31 Hz (low B on bass) |
| License | MIT, only permissive deps (MIT/BSD/Apache/zlib/MPL) | GPL projects (Guitarix, RocksmithToolkitLib, Rubber Band, aubio) are used as **reference only** |
| Latency target | ≤ 10 ms round trip, excluding the output device's own latency | 64–128 frame buffers at 48 kHz |
| Workflow | One branch per milestone, merged after the user verifies it | Commits on the milestone branch |

## 2. Findings from this machine

- Fedora 44, kernel 7.2 `PREEMPT_DYNAMIC`, PipeWire 1.6.10 with JACK compatibility (`pw-jack`) installed. Ryzen 9 5900X.
- .NET SDK 10.0.113 and 11.0 RC3 are installed. g++ and cmake are available; Rust is not.
- `ulimit -r` is 0 and the user is not in an `audio`/`realtime` group. PipeWire raises its own threads to real-time priority through RTKit, which is the reason to run our callback **on PipeWire's thread** instead of creating our own.
- The default sink is HDMI and the headset is wireless. Both add latency. For milestone verification we should measure latency on a wired path at least once, so we know our own contribution.
- No Real Tone Cable is plugged in yet. It's needed from M1 onward.

## 3. Architecture (proposed)

```
┌──────────────────────────── Fretbuzz process (CoreCLR) ─────────────────────────────┐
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
| Windowing/GPU | Silk.NET or SDL3 bindings (ppy/SDL3-CS) | MIT / zlib | S5 decides |
| Text | FontStashSharp / StbTrueTypeSharp | zlib / public domain | |
| Dev UI | ImGui.NET | MIT | |
| PSARC / SNG / Rocksmith XML | Rocksmith2014.NET (iminashi) | MIT | F#, reference or dependency. Audio is Wwise `.wem` (Vorbis), so the decode path needs research (ww2ogg/revorb licensing) |
| Guitar Pro 3–7, MusicXML | alphaTab | MPL-2.0 | Check whether the .NET build is still published; if not, port the importer |
| RB3 Pro Guitar MIDI | Own MIDI parser + C3/YARG documentation | — | Check the YARG.Core license before reusing code |
| Source separation (remove guitar from backing) | Demucs / HT-Demucs via ONNX | MIT | Offline processing, late milestone |
| Evaluation data | GuitarSet (hexaphonic, per-string annotations) | CC BY 4.0 | Ground truth for detection, including string ID |

## 5. Song content: legal note
- We ship **no** copyrighted songs. Users import files they own.
- Rocksmith PSARC/SNG decryption uses keys that are public, and MIT tools already embed them. Shipping them is a DMCA §1201 gray area. **Decision needed:** embed them in the repo, or require the user to provide them (a "key file" setting)? Embedding is what the community does; user-provided is safer.
- Guitar Pro files have no audio. Options: synthesize backing (SoundFont, later), or a "sync to my audio file" tool (tempo-map alignment with beat tracking). Deferred to the song milestones.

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
| **S3** | Can NAM WaveNet "standard" models run in C# with Vector256 at 48 kHz/64 frames using ≤ 15 % of one core? Is FFT convolution with a 64-sample head fast enough? | Benchmark (BenchmarkDotNet) + bit-exactness against NAM reference output | Port to C#, or bind native NAM |
| **S4** | Score-informed detection feasibility | Offline notebook-style console tool: feed audio + expected notes → per-note hit/miss/pitch error; evaluate on GuitarSet | ≥ 95 % single-note, ≥ 85 % chord verification. String ID accuracy measured (informational) |
| **S5** | Silk.NET vs SDL3 for windowing + GPU + ImGui + text, on all 3 OSes | Window drawing a scrolling 3D highway + ImGui + text at monitor refresh with zero GC allocations per frame | Pick the rendering stack |
| **S6** | Latency measurement method | Round-trip probe: emit a click on the output, capture it on the input via a loopback cable or the mic, and cross-correlate | A trustworthy number for every milestone from M1 on |

S1, S2 and S6 block M1. S3 blocks M5, S4 blocks the gameplay milestones, and S5 blocks the renderer. S4 can run in parallel with M1–M5.

## 8. Milestones

Phase 1 — **guitarist's audio stack**

| M | Name | Scope | Verification (by you) |
|---|---|---|---|
| M0 | Repo & spikes | Solution layout, CI (build + tests on 3 OSes via GitHub Actions if hosted), S1/S2/S6 | Spike reports with numbers |
| M1 | Pass-through | Audio engine core, backend abstraction, Linux backend, device/buffer selection, input gain, meters, xrun counter, minimal ImGui window, settings persistence | Plug in the Real Tone Cable, hear the clean guitar, measured round trip ≤ 10 ms (wired) |
| M2 | Tuner | MPM/YIN tuner on the analysis thread, strobe + needle views, tuning presets (standard, drop, open, half-step down, 7/8-string, bass 4/5) + custom tunings, reference A=440 adjustable | Tune by ear with Fretbuzz, cross-check with another tuner (±1 cent) |
| M3 | Cross-platform audio | WASAPI exclusive + ASIO (Windows), CoreAudio (macOS), our own drift-compensating resampler for split-device setups, N-input engine | Pass-through + tuner work on Windows (and macOS if hardware is available); no drift glitches over 1 h |
| M4 | Effects framework | Graph/chain model, lock-free param changes with smoothing, presets (JSON), built-in effects: gate, compressor, EQ, overdrive/distortion/fuzz (oversampled), chorus, phaser, flanger, delay, reverb, wah, volume/expression | Build a pedalboard in UI, save/load presets, no clicks when tweaking |
| M5 | Amp & cab | NAM model loading (.nam), IR loader (WAV), amp/cab blocks, tone presets, CPU meter | Load a TONE3000 capture + IR, sound matches the NAM reference plugin |
| M6 | Plugin API | `Fretbuzz.Sdk` NuGet: effect interface, parameter declaration, zero-alloc analyzer (Roslyn), hot reload via collectible ALC, sample plugin + template | Write a plugin, drop it in a folder, use it live, edit + reload without restarting |

Phase 2 — **learning & gameplay** (each one is scoped again in more detail when we get there)

| M | Name | Scope |
|---|---|---|
| M7 | Song model & importers | Normalized song model (tracks, tempo map, sections, notes with techniques, chords, fingerings, tunings), importers: PSARC/SNG (+ audio decode), Guitar Pro (alphaTab), MusicXML, RB3 MIDI; song library/scanner |
| M8 | Renderer & views | Own renderer (from S5), standard notation-free tab view, "technical" tab, 3D highway, left-handed + string-count aware, view settings; audio playback synced to the chart with A/V latency calibration |
| M9 | Detection engine | Productionize S4: calibration flow, note/chord/sustain/bend/mute/harmonic verification, string ID as an optional strictness level |
| M10 | Play mode | Scoring, accuracy feedback, streaks, per-section stats, difficulty levels (notes filtered per difficulty) |
| M11 | Learning | Exercises (chords, scales, riffs as data, easy to author), riff repeater with time-stretch (Signalsmith) and auto speed-up on accuracy, progression tracking |
| M12 | Local multiplayer | N players × own input device + tone chain + arrangement, split-screen views |
| M13 | Extras | Native song format + charting editor, backing-track separation (Demucs), online / mixed multiplayer |

## 9. Proposed repo layout
```
fretbuzz/
  docs/                 plan, spike reports, ADRs (one per big decision)
  src/
    Fretbuzz.Audio/     engine core, graph, ring buffers, resampler
    Fretbuzz.Audio.PipeWire/ .Wasapi/ .Asio/ .CoreAudio/
    Fretbuzz.Dsp/       effects, filters, FFT, convolution, NAM
    Fretbuzz.Analysis/  pitch, onset, detection
    Fretbuzz.Sdk/       public plugin API
    Fretbuzz.App/       app + UI
  spikes/               throwaway code, kept for the record
  tests/
```

## 10. Open questions for you
1. **Rocksmith keys:** embed them in the repo, or require users to provide them? (§5)
2. **Hosting:** GitHub (enables CI on Windows/macOS runners)? Public from the start?
3. **macOS hardware:** do you have a Mac for testing, or do we rely on CI plus someone else?
4. **Latency measurement:** can you do a loopback (output → guitar input via cable/attenuator)? Otherwise S6 uses the ATR2100x mic next to a wired speaker.
5. Is **CLAP/VST3 hosting** desirable later as a second plugin path? Both SDKs are MIT now. It doesn't affect M1–M6.
