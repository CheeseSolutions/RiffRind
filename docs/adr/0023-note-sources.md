# ADR 0023: Generated inputs and note sources (engine ABI 12)

- Status: accepted (2026-12-01, planned with the user: "engine note source"), built on `k1-keyboard`. Measured in
  [S8](../spikes/S8-note-source.md). The keyboard it serves: [keyboard.md](../keyboard.md). Builds on
  [ADR 0001](0001-isolated-nativeaot-audio-engine.md), [ADR 0005](0005-effect-chains.md) and [ADR 0019](0019-instruments.md).
- Context: a keyboard reports its notes instead of sending sound. Its sound has to be made somewhere, with the
  latency rule of everything else here, and it should go through the seat's tone like a guitar does, be heard by
  the song tones' Listen, and be recordable. The alternatives were a synthesizer in the app that writes samples
  into an input feed (a ring's worth of delay plus the app's scheduling, and the app's garbage collector in the
  signal path) or a separate output path for instruments (a second mixer beside the inputs).

## Decisions

| Topic | Decision |
|---|---|
| A keyboard is an input | Seat k stays engine input k. An input has a source (`InputConfig.Source`): a capture device's channel, or **generated**: nothing is captured, the input starts silent each block. Gain, chain, chain switching, feeds, meters and the mix are the same code for both. |
| Backends don't know | `EngineApi.Start` hands a backend the captured inputs only (`EngineConfig.CapturedOnly`) and tells the kernel which of the backend's inputs each of its own is (`EngineCore.SetInputs`). No backend changed. An engine with only generated inputs runs (PipeWire and JACK open no capture port; WASAPI's and ASIO's loops are driven by the output). |
| Note sources | `rr_notes_open(input, voice)` gives a `NativeNoteRing` (SPSC, 16-byte events: pitch, velocity, time). The host writes events from whatever thread the device reports on; the audio thread drains the ring at the top of each block and plays the events on a voice into the input, after the input's gain and before its chain. One source per input. Closing it lets its notes go. |
| The voice is in the engine | `RiffRind.Dsp.Instruments.KeysVoice`: an electric piano of two sine operators and a tine, 32 notes, deterministic, no allocation. Voices are made up front, one per input; only the audio thread touches them. `NoteVoice` names the voice so that others (and instrument plugins) can take the same slot later. |
| One model of the sound | `PartSynth` plays a keyboard part offline through the same `KeysVoice` (`Synth.Keyboard.KeyboardSynth`, sample-accurate), so an audition and live playing sound alike. |
| Timing | An event sounds from the start of the next block (S8: half a block on average, one at most). The event's time is carried in the ABI but not used yet. |
| Meters and taps | A generated input's meter shows what its note source plays. An input tap (the DI) of a generated input is silent: there is no DI; the processed recording has the keys. |

## Consequences

- ABI 12: `InputConfig`'s reserved field became `Source` (the layout is unchanged), two new exports, a new shared
  memory layout. The native engine was republished.
- The app's side is small: `NoteInputs` opens a source for a seat that has a note device and hands it to the seat's
  `NoteInput` as its sound; `MachineSettings.ToEngineConfig` marks such a seat's input as generated.
- A note device's thread writes into the ring through a lock in the app (one writer at a time: the device, and the
  UI thread when a device goes away with keys down). The lock is never taken on the audio thread.

## Not built

- Events placed inside their block (see S8).
- Instrument plugins (CLAP and VST3 note events) as a voice.
- A sustain pedal, pitch bend, other controllers: the ring carries note on and off only.
- Notes as a tap (recording what was played as events): takes of a keyboard are not recorded yet.
