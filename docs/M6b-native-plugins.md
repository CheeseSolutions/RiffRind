# M6b: CLAP and VST3 hosting

Load CLAP and VST3 effects into the chain, edit them in their own editors, and save them in presets. Design: [ADR 0008](adr/0008-native-plugin-hosting.md).

## Using it

1. Install plugins in the standard folders:
   - Linux: `~/.clap`, `/usr/lib{,64}/clap`, `~/.vst3`, `/usr/lib{,64}/vst3`, plus `CLAP_PATH`;
   - Windows: `Common Files\CLAP`, `Common Files\VST3`.
2. Fretbuzz scans new and changed files at start. **Rescan** looks again; Shift + Rescan scans everything.
3. Pedalboard → **Add CLAP/VST3...** (searchable) lists the effects. Instruments are left out.
4. Each block shows:
   - the plugin's parameters with its own value texts (list parameters as choices, a search box when there are many);
   - the latency it adds;
   - **Open editor** for the plugin's own window.
5. Edits, from the sliders or the editor, are saved into the block's state about a second after they stop. Presets include the state.

Files that fail to scan are listed under "N plugin file(s) couldn't be loaded". Plugin warnings and errors appear under the add box.

## Pieces

| Where | What |
|---|---|
| `src/Fretbuzz.Hosting/NativePlugin.cs` | Format-independent instance: parameter queue, audio try-lock, activation handshake, flushes |
| `src/Fretbuzz.Hosting/NativePlugins.cs` | Instance registry, main loop (timers, fds), `Describe` (what a file offers) |
| `src/Fretbuzz.Hosting/Clap.cs` | CLAP host: entry/factory, params, audio ports, state, latency, gui, timers, fds, thread check, log |
| `src/Fretbuzz.Hosting/Vst3.cs` | VST3 host: COM objects (host app, component handler, parameter changes, streams, frame, run loop, messages), bundles, state |
| `src/Fretbuzz.Hosting/PluginWindow.cs` | Editor windows: X11, Win32 |
| `src/Fretbuzz.Engine/NativePluginControl.cs` | The control API's types: `NativePluginRequest` / `NativePluginResponse` (the JSON of `fb_native_request`) |
| `src/Fretbuzz.Engine.Core/NativeControl.cs` | Runs a control request against `Fretbuzz.Hosting`; `NativeBlock.cs` is the chain block |
| `src/Fretbuzz.Plugins/Native/NativePluginCatalog.cs` | Folder scan in child processes, cache `~/.config/fretbuzz/native-plugins.json` |
| `src/Fretbuzz.Plugins/Native/NativeHost.cs` | Blocks ↔ instances, activation at the device rate, state saving |
| `tests/plugins/` | C test plugins (CLAP, VST3) built with gcc by the test project |
| `third_party/` | CLAP headers (MIT), VST3 C API header (BSD-3) |

Engine ABI v6 adds:

- `fb_native_request` / `fb_native_response` (JSON ops: `scan`, `create`, `destroy`, `info`, `activate`, `state.get`, `state.set`, `gui.open`, `gui.close`, `status`);
- `fb_native_idle`;
- since ABI v9 the requests and answers are the typed records in `Fretbuzz.Engine` (an instance's details are under `"info"`); hosts call `IEngine.NativeRequest(NativePluginRequest.Create(...))`, not JSON;
- `fb_native_param_get` / `fb_native_param_set` / `fb_native_param_text`.

## Measured

- Verified by the user (2026-11-16) with real CLAP and VST3 plugins: scanning, parameters, editors, preset save and restore.

- Both test plugins in the NativeAOT engine, live on PipeWire at 128 frames / 48 kHz, output muted: 0 late callbacks, 0 xruns, callback p99 15 µs with both in the chain.
- The editor window's X11 event handling was checked against a real XWayland window (`FRETBUZZ_GUI_TESTS=1`).

## Tests

`tests/Fretbuzz.Hosting.Tests` (21) run the C test plugins through the engine's JSON API and audio callback:

- CLAP and VST3 scan, create, parameters both ways;
- threading checks (the CLAP plugin counts calls on the wrong thread);
- flushes while audio is stopped (CLAP params.flush, VST3 zero-sample process);
- timers, callbacks, latency changes, restartComponent;
- state round trips, rate changes, destroying a running instance;
- the app's catalog (formats, cache, scan failures) and NativeHost (state saving and restoring).

## Not verified yet

- Windows: Win32 editor windows, VST3 on Windows (COM byte order), CLAP/VST3 folders. Unverified, like the rest of the Windows path (PLAN §9c).
- macOS: no editors, no VST3 bundle entry (stub).
