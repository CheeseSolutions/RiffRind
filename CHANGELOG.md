# Changelog

All notable changes to this project are documented in this file. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). It is generated from `changes/unreleased/` at each
release (`dotnet cheese changes release`).

## [0.3.0] - 2026-12-13

### Added
- Light and High contrast looks join the dark one: pick one under Settings › Display › Colours, or let RiffRind follow your system's light or dark setting.

  Pedals, amps and their knobs look the same in every theme. The highway and the keyboard stay a dark stage; High contrast makes their lines, words and string colours brighter. The tab and the sheet music follow the theme: dark ink on light paper in Light, bright ink on black in High contrast.

- RiffRind draws its own window frame: minimize, maximize and close sit in the page's header, which also moves the window; double-click it to maximize.

  Double-clicking the header to maximize works on Windows and in Wayland sessions on Linux, but not in X11 sessions; the maximize button works everywhere.

### Changed
- The app icon fills its canvas, so it looks as large as the other CheeseSolutions apps' icons.

## [0.2.0] - 2026-12-12

### Added
- RiffRind now runs natively on ARM64 Linux and Windows PCs.
- RiffRind can be installed and updated through the CheeseSolutions Flatpak repository.

  `flatpak install --user https://cheesesolutions.github.io/flatpak/io.github.CheeseSolutions.RiffRind.flatpakref`. The
  Flatpak sees plugins in `~/.clap` and `~/.vst3`; plugins installed system-wide are outside its sandbox.

## [0.1.0] - 2026-12-12

### Added
- Packages for Linux (AppImage, deb, rpm, tar.gz) and Windows (Setup.exe, portable zip), with the isolated audio engine inside.
- RiffRind tells you on the main menu when a new version is out. An installed copy (the AppImage, the Windows install) downloads and installs it when you quit, or right away; Settings > Updates turns the check off, follows the nightly builds and checks now. What's new shows once after an update.

### Changed
- Tones, amp models, IRs, plugins and themes move once to the suite's data folder (~/.local/share/CheeseHub/RiffRind; on Windows %LOCALAPPDATA%\CheeseHub\RiffRind), and the song library and cover caches to its cache folder; settings stay where they are. RIFFRIND_HOME or CHEESEHUB_HOME moves all of them.
- RiffRind is licensed under GPL-3.0-or-later with a plugin exception: plugins built on RiffRind.Sdk (MIT), CLAP or VST3 may use any license.
- Fretbuzz is now RiffRind, part of the CheeseSolutions suite. Settings move once from ~/.config/fretbuzz to ~/.config/CheeseHub/RiffRind (on Windows %APPDATA%\CheeseHub\RiffRind), and songs and recordings from ~/Music/Fretbuzz to ~/Music/RiffRind.
- RiffRind takes the CheeseSolutions palette: zinc greys, a brighter red accent that is easier to read, and the suite's status colours. The amp's cream panel and the gear keep their look.

### Fixed
- A C# plugin is no longer marked as allocating on the audio thread because of the runtime's one-time work in its first block.
- On Windows, RiffRind no longer opens a console window beside the game.
