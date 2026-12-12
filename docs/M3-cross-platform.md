# M3: cross-platform audio, multiple inputs, taps

Branch `m3-cross-platform`. Scope as agreed ("Split M3"):
- **Built and tested on Linux:** the N-input engine, per-consumer taps, and the drift compensator.
- **Written for Windows, and run under Wine where possible:** WASAPI and ASIO. The user verifies them on Windows.
- **Stub:** CoreAudio.

## What changed

- **Engine ABI v3:**
  - Up to 4 inputs, each with its own device, channel, gain, meter, clip counter and connection state. All inputs are mixed for now; per-input chains come with M4.
  - **Taps** replace the single tuner tap: `rr_tap_create`/`rr_tap_destroy`. Each consumer (tuner, later the recorder and note detection) gets its own ring with the signals it wants, frame-interleaved: raw input *k* (before gain, i.e. DI for re-amping) and/or the chain output (before master volume).
  - A full ring drops whole blocks, so channels stay aligned. `destroy` waits until no callback is still writing.
  - `EngineConfig.Flags` was the reserved int; it now holds `AllowSharedMode`.
- **App:**
  - An "Inputs" section to add or remove an input and set its device, channel, gain and meter.
  - "Output" (volume, mute, meter).
  - The tuner picks its input when there are several.
  - "Allow shared mode" appears for WASAPI.
  - Settings v2 migrates single-input v1 files; tested on the real settings file, which auto-starts with the cable on `in_1`.
- **Linux backends:** one port per input, each linked to its own device and channel. JACK does the same.
- **`DriftCompensator`** (`src/RiffRind.Audio`); see ADR 0004 for the design.
- **`SampleCodec`:** int16/24/32, 32-bit with 16/18/20/24 low bits (ASIO), float32/64, planar or interleaved.
- **`RiffRind.Audio.Windows`:** `WasapiBackend` (exclusive and event driven, with optional shared mode, input reconnect, QPC timestamps) and `AsioBackend` (STA driver thread, reset handling, `outputReady`).
- **`RiffRind.Audio.CoreAudio`:** a stub.
- **Probe:**
  - `--backend pipewire|jack|wasapi|asio`;
  - `--in` may be repeated as `device[@channel]`;
  - `--shared`;
  - the command word can be anywhere.

## Measured

Drift compensator, in simulation with a 1 kHz sine, after 25 s of settling:

| Drift | In/out blocks | Drift estimate | Fill vs target (max deviation) | Residual vs ideal sine | Glitches |
|---|---|---|---|---|---|
| 0 ppm | 64/64 | −0.3 ppm | 0.5 frames | −79 dB | 0 |
| +150 ppm | 64/64 | 149.9 ppm | 1.6 | −67 dB | 0 |
| −300 ppm | 64/64 | −299.9 ppm | 1.4 | −69 dB | 0 |
| +250 ppm | 480/64 | 249.2 ppm | 1.3 | −70 dB | 0 |
| −120 ppm | 32/128 | −119.8 ppm | 1.6 | −65 dB | 0 |
| ±900 ppm | 64/64, 128/64 | ±900 ppm (±0.3) | ≤ 2 | −73 dB | 0 |

- Jitter of 0.5 ms is included; the residual is dominated by the loop reacting to jitter.
- Without jitter, the resampler alone measures −101 dB at 82 Hz, −87 dB at 440 Hz, −78 dB at 2 kHz and −77 dB at 8 kHz.
- Target fill: 162 frames (3.4 ms) for 64/64 blocks with 0.5 ms jitter allowed. On Windows the 1 ms default jitter margin applies.

Wine 11 runs WASAPI over PipeWire. Exclusive mode is refused there (`0x8889000E`), so these runs used `--shared`:
- Rocksmith cable and ATR mic as two inputs on separate capture threads, ATR as output: running, 0 xruns, 0 GC, 0 bytes allocated in the callback.
- Tuner on a −7.21-cent A2 test tone through WASAPI, the compensator and a tap reads **−6.7 to −7.0 cents** once settled. The ≈ 0.3 cent offset matches the 130–280 ppm by which Wine's own capture and render pacing differ, and the loop correctly follows the render clock.
- Wine also exposed three real issues, all fixed and covered by tests:
  - backlog bursts;
  - integrator windup;
  - packets stamped at delivery.

## To verify on Windows (user)

You need the .NET 10 SDK and the Visual Studio C++ build tools (NativeAOT needs the MSVC linker). Then:

1. Run `dotnet test RiffRind.slnx`: everything should pass.
2. Publish the engine with `dotnet publish src/RiffRind.Engine.Native -c Release -r win-x64 -o artifacts/engine/win-x64`, then build the app with `dotnet build src/RiffRind.App`.
3. List devices with `dotnet run --project tools/RiffRind.Probe -- --native --backend wasapi list`. The endpoint ids look like `{0.0.1.00000000}.{...}`.
4. Run a pass-through: `... -- --native --backend wasapi run --in "<cable id>" --out "<output id>" --frames 64 --seconds 30`.
   - Expect `Running`, `xrun 0`, `gc 0 alloc 0`. Report the `lat cap/play` numbers.
   - If it says exclusive mode is disabled: Sound settings > the device > Advanced > allow exclusive control.
5. **The M3 exit criterion:** the same command with `--seconds 3600` while you play now and then. `xrun` must stay 0 (an xrun includes compensator underruns and resyncs).
6. In the app, pick WASAPI and play: the tuner, input meters, and unplugging and replugging the cable (it should reconnect within about 1 s).
7. ASIO, if you have a driver (an interface's own, or ASIO4ALL / FlexASIO): choose the same driver for input and output, start at 64 frames, and report latency and xruns. Changing the buffer in the driver's control panel should restart the stream by itself.

## Known limits

- **WASAPI:**
  - The output is not reopened after it disappears; the status shows an error, and Start fixes it.
  - An input on the output's own interface still goes through the compensator, which costs about one input period.
- **ASIO:** one driver for everything (an ASIO rule); 64-bit only.
- **CoreAudio:** not implemented (no hardware).
