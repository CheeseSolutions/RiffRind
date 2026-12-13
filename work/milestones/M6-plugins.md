# M6: C# plugin API

Write an effect in C#, drop it in a folder, use it live; edit, rebuild, and it reloads without restarting the app. Design: [ADR 0007](../../docs/adr/0007-plugin-hosting.md).

## Pieces

| Project | What |
|---|---|
| `src/RiffRind.Sdk` | The plugin API (NuGet package `RiffRind.Sdk`): `Effect`, `EffectInfo`, `ParamInfo`, `Smoothed`, `Db`, `[AudioThread]` |
| `src/RiffRind.Sdk.Analyzers` | RR0001: allocations in `Process`, `Reset`, `OnParamChanged` and `[AudioThread]` members. Ships inside the SDK package |
| `src/RiffRind.Plugins` | Host: `PluginLibrary` (loading, hot reload), `PluginHost` (bridges, worker, inline callback), `PluginInstance` |
| `src/RiffRind.Audio/PluginBridge.cs` | Engine side: shared-memory bridges, `HostBlock` (ABI v5) |
| `samples/RiffRind.SamplePlugins` | Tremolo (mono) and Auto-pan (stereo) |
| `samples/install-plugin.sh` | Build a plugin project and install it into the plugins folder |
| `templates/riffrind-plugin` | `dotnet new riffrind-plugin` |

## Using plugins

Plugins live in `~/.local/share/CheeseHub/RiffRind/plugins/` (Windows: `%LOCALAPPDATA%\CheeseHub\RiffRind\plugins`), either as `X.dll` directly in it or as `X/X.dll` with dependencies next to it. The Pedalboard tab's "Add effect…" list shows them under **Plugins**, and "Open plugins folder" opens the folder.

Each plugin block shows:

- **Runs**: *Isolated* (default: own real-time thread, +1 buffer of latency, the app's GC can't glitch the audio) or *Inline* (no added latency, a GC in the app can click). Saved in presets.
- average and worst time per block, and the number of late blocks (isolated: played dry);
- bytes allocated while processing (should be 0);
- the exception if the plugin threw. The block then passes its input through until you press **Restart**.

Presets store plugin blocks as `"Type": "plugin", "Plugin": "Assembly/id"` (tone files; the engine's wire spells them camelCase). A preset with a plugin that isn't installed loads without it, says so, and picks it up once it appears.

## Writing a plugin

```sh
dotnet pack src/RiffRind.Sdk -o ~/riffrind-nuget                 # until the SDK is on nuget.org
dotnet nuget add source ~/riffrind-nuget -n riffrind-local
dotnet new install templates/riffrind-plugin
dotnet new riffrind-plugin -n MyFuzz && cd MyFuzz
# edit MyEffect.cs, then:
path/to/riffrind/samples/install-plugin.sh .
```

Rules (also in the SDK's XML docs):

- `Process(left, right)` works in place. `right` is empty while the signal is mono, unless `MakesStereo` is set.
- `Process`, `Reset` and `OnParamChanged` run on the processing thread: no allocations, locks or I/O. Allocate in the constructor or `OnPrepare`. RR0001 checks this at build time (an error in the template and the samples); the host counts allocations at run time.
- `Info` must return the same description every time. Its `Id` must stay stable, because presets store it.
- Smooth parameters that change gain (`Smoothed`), or knob turns click.

## Measured (this machine)

- The isolated worker gets SCHED_FIFO 20 through rtkit (`RLIMIT_RTPRIO` is 0 here). It wakes within the cycle, and the tests saw no misses.
- A test plugin block costs about 21 µs on average, including the first call's JIT.
- The sample plugins allocate 0 bytes per block.
- Live, NativeAOT engine on PipeWire at 128 frames / 48 kHz, output muted, Tremolo isolated followed by Auto-pan inline, 5 s with a forced full compacting GC in the middle:
  - 1870 blocks each, 0 late isolated blocks, 0 late callbacks, 0 xruns;
  - 2.1 µs (isolated) and 3.5 µs (inline) average per block;
  - about 1.1–1.2 ms worst, which is the first call's JIT;
  - 0 bytes allocated.
- Hot reload: the old context unloads once its objects are disposed (tested with `WeakReference` after reloading with and without the effect).

## Tests

`tests/RiffRind.Plugins.Tests` (9) compile plugins with Roslyn into a temporary folder and run them through the in-process engine's callback:

- isolated timing (exactly one block late, no misses, no allocations);
- inline parameters, fault and restart, the allocation counter;
- hot reload with unload;
- bridge teardown and missing plugins;
- the file watcher with copy-then-rename;
- the real sample build.

`tests/RiffRind.Sdk.Tests` checks the analyzer's findings line by line. `RiffRind.Audio.Tests/PluginBridgeTests` covers the engine side of the protocol.

## Open

- Windows: MMCSS and `WaitOnAddress` are unverified, like the rest of the Windows audio path.
- Plugin GUIs: parameters only (sliders, choices, toggles) for now.
- Native CLAP/VST3 hosting is M6b.
