# Changelog

All notable changes to this project are documented in this file. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). It is generated from `changes/unreleased/` at each
release (`dotnet cheese changes release`).

## [0.4.0] - 2026-12-16

### Added
- A song's page: its sections with what each is about and your best, chords in the song's own shapes, progression, scales and techniques; practice or listen to one section from there. It replaces the details list.
- A song's page leads to the lessons: what the song and each of its sections ask of you, with the lesson for each chord kind, progression, scale and technique, and a tick where you have done them all. A chord opens in the Reference.
- Mouse and keyboard habits: icon buttons say what they do when the pointer rests on them, a mouse's Back button goes back, a double-click plays a song, the Delete key deletes the chosen instrument, profile, tone or take, a click pauses a song and a click on the progress line jumps there in practice, a song pauses when you switch to another window, and the window opens at the size you left it.
- Songs setup: browse for another song folder, and choose your Rocksmith key file with a browser (RiffRind copies it into place); the keys note wraps instead of being cut off.
- The logo on the main menu and as the window's icon, a guitar demo song in the library, and an "Amp + cab" tone that sounds without any file.
- The result at a song's end shows how each section went and offers the weakest one for practice; pausing when you switch to another window can be turned off (Settings, Display).
- Undo and redo on the pedalboard (Ctrl+Z, Ctrl+Y), files and folders dropped on the window (songs, song folders, .nam amps), fine adjust with Shift and double-click reset on knobs, a dropdown list's scrollbar that can be grabbed.

### Changed
- Lessons can show the hands beside their words (the first lesson does), and the setup steps (latency, your guitar, the set-up check) are grouped rows instead of wide buttons and loose lines.
- Plainer words: "Player 1" for "Seat 1", "Instruments" for "Gear", the buffer in milliseconds, proper plurals; developer tools (the detection take, a C# plugin's timing) are behind a switch in Settings, Details.
- Playing a song is one run from the top to the end: no skipping while your playing is judged. The pause menu opens practice on the section you are in, and the song goes on a moment before where you paused.
- Playing a song: the bar names the part and its tone on one line, shows the keys as key caps and no longer repeats the score the highway shows; a finished song shows how it went (notes hit, best streak, timing, techniques, your best before) with Play again as the main button.
- Songs without a cover get a tile in a colour of their artist's; the README has screenshots and says how each kind of install updates.
- The pause menu shows everything at once, in two groups, with the song's sections and where you are on top; recording is a switch.

### Fixed
- Back from a lesson, the keyboard's focus is where it was, not on the page's first button.
- Buttons whose words change (recording, the plugin editor, the setup steps) keep the keyboard's focus.
- Ghost hands: placing the fretting hand costs about a third less on the processor, most in bends, where Hurricane got laggy.
- Ghost hands: pressing fingertips stand on their pads instead of curling onto their nails (the index on the string nearest the palm, as at the end of Hurricane's intro).
- With JACK, RiffRind now says so when the audio server refuses to run its processing, instead of starting without sound.
- Notes just before a pause are judged, and notes played again after going back no longer count twice.
- Song details no longer crashes on songs whose parts have sections of their own; a lesson for another instrument no longer claims it isn't written; the tuning editor and the pedalboard ask before changes or a pedal are lost.
- The dashed outlines of scales and arpeggios on the highway lie on their strings, along the fretboard's curve, instead of below them.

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
