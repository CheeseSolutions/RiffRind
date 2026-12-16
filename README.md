<div align="center">
  <img src="packaging/icon/icon.svg" width="128" alt="RiffRind icon">

  # RiffRind

  **A guitar amp and effects rig, and a game that teaches you to play, for guitar, bass and keyboard.**

  <!-- cheese:badges -->
  [![CI](https://img.shields.io/github/actions/workflow/status/CheeseSolutions/RiffRind/ci.yml?branch=main&label=CI)](https://github.com/CheeseSolutions/RiffRind/actions/workflows/ci.yml)
  [![Latest release](https://img.shields.io/github/v/release/CheeseSolutions/RiffRind?label=release)](https://github.com/CheeseSolutions/RiffRind/releases/latest)
  [![Nightly](https://img.shields.io/github/v/release/CheeseSolutions/RiffRind?include_prereleases&label=nightly)](https://github.com/CheeseSolutions/RiffRind/releases)
  [![License: GPL-3.0-or-later](https://img.shields.io/badge/license-GPL--3.0--or--later-blue)](LICENSE)
  ![Platforms: Linux | Windows](https://img.shields.io/badge/platforms-Linux%20%7C%20Windows-lightgrey)
  <!-- /cheese:badges -->
</div>

Plug your guitar into the computer and RiffRind is your amp, your pedalboard and your teacher. It plays at low
latency, follows the notes you play, and shows each song on a scrolling highway with animated hands that show the
fingering. *Formerly Fretbuzz.*

## Features
- **Amp and effects:** a tuner, a pedalboard of built-in effects, Neural Amp Modeler (`.nam`) amp captures and cabinet
  impulse responses, tones saved in a library and per song.
- **Plugins:** C# effect plugins with hot reload (the MIT-licensed `RiffRind.Sdk` and a `dotnet new riffrind-plugin`
  template), plus CLAP and VST3 hosting.
- **Low latency:** an isolated NativeAOT audio engine on PipeWire or JACK (Linux) and WASAPI or ASIO (Windows).
- **Songs:** imports Guitar Pro 3–7, MusicXML, MIDI, Rock Band 3 Pro Guitar/Bass and Rocksmith 2014 songs (Rocksmith
  decryption keys are yours to provide; none ship with RiffRind).
- **Play along:** note detection with a wait mode, practice loops and slow-down, scoring, and a recorder.
- **Songs from the inside:** each song's sections with their chords, progression, scales and techniques, and the lesson
  for each of them.
- **Learn:** over 130 lessons, music theory labels, and ghost hands that animate the fretting and picking hands (and both
  hands on a keyboard, with sheet music on a grand staff).
- **Instruments are data:** 4–8 strings, bass, any tuning, left-handed views.

## Screenshots
| | |
|---|---|
| ![The main menu](docs/screenshots/menu.png) | ![A song on the highway, with the ghost hands](docs/screenshots/play.png) |
| ![The Studio: a tone's pedals](docs/screenshots/studio.png) | ![A lesson with the hands beside its words](docs/screenshots/lesson.png) |

## Install
<!-- cheese:install -->
**[Download the latest release](https://github.com/CheeseSolutions/RiffRind/releases/latest)**

| OS | Recommended | Also available |
|---|---|---|
| Windows | Setup.exe (per user, no admin) | Portable zip. winget: not yet |
| Linux | [Flatpak](https://cheesesolutions.github.io/flatpak/io.github.CheeseSolutions.RiffRind.flatpakref) (`io.github.CheeseSolutions.RiffRind`) or AppImage | [apt/dnf repo](https://cheesesolutions.github.io/packages/) (`riffrind`), .deb, .rpm, tar.gz. AUR: not yet |

Nightly builds: the pre-releases on the [releases page](https://github.com/CheeseSolutions/RiffRind/releases); a nightly install updates to newer nightlies.
<!-- /cheese:install -->

## Updating
Settings → Updates says how your copy is updated. An install from Setup.exe or the AppImage updates itself (when you
quit, or right away if you choose); a Flatpak, deb or rpm is updated by your package manager, and RiffRind tells you
when there is a new version; a copy run from a folder doesn't update.

## Development
You need the .NET 11 SDK and gcc (NativeAOT links the audio engine with it; it also builds the C test plugins). On
Linux, PipeWire or JACK.

```sh
scripts/publish-engine.sh      # the isolated audio engine for this machine (without it the engine runs in-process)
dotnet build
dotnet test
dotnet run --project src/RiffRind.App
```

[docs/PLAN.md](docs/PLAN.md) and [docs/adr/](docs/adr/) explain the design; [docs/code-quality.md](docs/code-quality.md)
has the rules for changes.

## Contributing
PRs welcome. Sign off commits (`git commit -s`, DCO). See [CONTRIBUTING.md](CONTRIBUTING.md).

## License
<!-- cheese:footer -->
[GPL-3.0-or-later](LICENSE). Part of the [CheeseHub](https://github.com/CheeseSolutions/CheeseHub) suite.
<!-- /cheese:footer -->

With a [plugin exception](PLUGIN-EXCEPTION.md): plugins built on `RiffRind.Sdk` (MIT), CLAP or VST3 may use any
license. Vendored components and their licenses are listed in [third_party/README.md](third_party/README.md).
