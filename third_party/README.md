# Third-party code

The CLAP and VST3 headers only build the C test plugins in `tests/plugins` (the engine declares its own interop structs). The ww2ogg codebooks ship with Fretbuzz.Songs (embedded) to convert Rocksmith audio.

| Folder | What | Version | License |
|---|---|---|---|
| `clap/` | CLAP plugin API headers (github.com/free-audio/clap) | 1.2.10 (a47f6ba) | MIT |
| `vst3_c_api/` | VST3 C API header (github.com/steinbergmedia/vst3_c_api) | 93a116f | BSD 3-clause (Steinberg) |
| `ww2ogg/` | Packed Vorbis codebooks (aoTuV 603) from ww2ogg (github.com/hcs64/ww2ogg); the converter itself is ported to C# in `src/Fretbuzz.Songs/Audio/WemToOgg.cs` | 14ed9b0 | BSD 3-clause (Xiph.org, Adam Gashlin) |
