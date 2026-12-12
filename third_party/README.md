# Third-party code

The CLAP and VST3 headers only build the C test plugins in `tests/plugins` (the engine declares its own interop structs). The ww2ogg codebooks ship with RiffRind.Formats.Wem (embedded) to convert Rocksmith audio. The fonts ship with RiffRind.Render (copied to `fonts/` next to the app) for the game views. The Lucide icons are drawn into one picture (`assets/ui/icons.png`, by `scripts/icons.sh`) that ships with RiffRind.Ui, with their license beside it.

| Folder | What | Version | License |
|---|---|---|---|
| `clap/` | CLAP plugin API headers (github.com/free-audio/clap) | 1.2.10 (a47f6ba) | MIT |
| `vst3_c_api/` | VST3 C API header (github.com/steinbergmedia/vst3_c_api) | 93a116f | BSD 3-clause (Steinberg) |
| `ww2ogg/` | Packed Vorbis codebooks (aoTuV 603) from ww2ogg (github.com/hcs64/ww2ogg); the converter itself is ported to C# in `src/RiffRind.Songs/Audio/WemToOgg.cs` | 14ed9b0 | BSD 3-clause (Xiph.org, Adam Gashlin) |
| `fonts/` | Noto Sans Regular + Bold (github.com/notofonts/latin-greek-cyrillic) and Noto Sans Math (github.com/notofonts/math; only its arrows, accidentals and shapes are used), unmodified, from Fedora's google-noto-sans-fonts and google-noto-sans-math-fonts | 20251201 | SIL OFL 1.1 (fonts only, user's decision 2026-11-16) |
| `fonts/Oswald-SemiBold.ttf` | Oswald SemiBold (github.com/googlefonts/OswaldFont, `fonts/ttf`), unmodified: the display face of the menus | main, 2026-12-08 | SIL OFL 1.1 (`fonts/OFL-Oswald.txt`) |
| `fonts/Bravura.otf` | Bravura (github.com/steinbergmedia/bravura, `redist/otf`), unmodified: the SMuFL music symbols of the keyboard's staff | master, 2026-12-08 | SIL OFL 1.1, Reserved Font Name "Bravura" (`fonts/OFL-Bravura.txt`) |
| `lucide/` | Lucide icons (lucide.dev; npm `lucide-static`): the SVG files of the icons the UI uses (`src/RiffRind.Ui/Icon.cs` is the list), unmodified | 1.89.0 | ISC (Lucide contributors; parts MIT, from Feather) |
