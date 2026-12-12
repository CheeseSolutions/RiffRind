# ADR 0009: One song model, importers per format, own Rocksmith reader

- Status: accepted (M7, 2026-11-16)
- Context: PLAN §1 (songs normalize into one model), §4 (technology), §5 (Rocksmith keys)

## Context

RiffRind plays charts from Rocksmith (PSARC with SNG, or arrangement XML), Guitar Pro, MusicXML and RB3 Pro Guitar MIDI. The views (M8), detection (M9) and play mode (M10) must not care where a song came from.

## Decision

- **One model** (`RiffRind.Songs.Song`):
  - Times are seconds from the start of the audio. Beats carry bar numbers, plus tempo changes, time signatures and sections.
  - Tracks hold the tuning as MIDI pitches from the lowest string up (string count and instrument are data), capo and cent offset.
  - Notes are per string (0 = lowest) with technique flags, slides, bends in semitones, finger and chord membership. Chords are shapes plus times. Rocksmith hand positions, held shapes and tones are included.
  - Rocksmith's dynamic difficulty is kept: phrases with their top level, and the notes of every level. `Track.Notes` is the full chart (each phrase at its top level).
  - Audio is a lazily opened stream (`SongAudio`), since PSARC audio lives inside the archive.
- **Formats repeat-expand into the linear performance.** Guitar Pro repeats and alternate endings are played out through alphaTab's MIDI generator, so every consumer sees one timeline.
- **Rocksmith: own PSARC/SNG reader**, written against the documented layout and checked field by field against Rocksmith2014.NET (MIT, F#; not on NuGet). That avoids an F# dependency for about 600 lines of C#. Rocksmith XML is read into the same intermediate as SNG, so both convert through one path.
- **Keys:**
  - The user provides them in `~/.config/CheeseHub/RiffRind/rocksmith-keys.json`. Nothing in the repo embeds them, including the tests, which encrypt their own files with random keys.
  - Archives that failed only for lack of keys are retried once a key file exists.
- **Audio:**
  - Rocksmith's Wwise `.wem` is converted to Ogg Vorbis by a C# port of ww2ogg (BSD 3-clause). The aoTuV 6.03 codebook library is embedded.
  - The port writes correct granule positions itself, so revorb isn't needed.
  - Decoding uses NVorbis (MIT).
- **Guitar Pro / MusicXML:** alphaTab's .NET package (MPL-2.0), used unmodified as a NuGet dependency. MPL is file-level copyleft: using the binary puts no obligations on RiffRind's own code. Modifying alphaTab's files would mean publishing those changes.
- **RB3:** an own MIDI reader. YARG.Core's code wasn't used (license not checked; the format is documented by the C3 community).
- **The library** caches a summary per file (size + mtime) in `~/.config/CheeseHub/RiffRind/library.json`. Importing runs on a background thread, never near the audio thread.
- **No native song format yet** (PLAN M13).

## Consequences

- The SNG layout is checked against the reference implementation but not yet against a real file here: that needs the user's keys. The same applies to real `.wem` files with the shipped codebook library. The round-trip tests prove the converter's logic, not the codebook file.
- Archives with several songs (the on-disc `songs.psarc`) import without audio. Pairing audio needs the Wwise sound banks; not done yet.
- alphaTab brings AlphaSkia's managed assembly along (no native Skia unless rendering is used). About 2.4 MB.
- RB3 charts split into audio stems only play `song.ogg` for now.
