# M7: Song model and importers

Everything RiffRind can play turns into one `Song` (see [ADR 0009](../../docs/adr/0009-song-model-and-importers.md)). The Songs tab lists the library and shows what an import produced. Playing songs comes with M8.

## Formats

| Format | Files | Notes |
|---|---|---|
| Rocksmith 2014 | `.psarc` (DLC, CDLC, `songs.psarc`) | Needs the user's keys. Lead/rhythm/combo/bass arrangements; vocals and show lights are skipped. Audio: the `.wem`, converted to Ogg Vorbis |
| Rocksmith XML | `*_lead.xml`, `*_bass.xml`... in a folder | The unencrypted CDLC source format (EOF, DLC Builder). No keys. Audio: an `.ogg` or `.wav` in the same folder (M9 added it) |
| Guitar Pro | `.gp3`, `.gp4`, `.gp5`, `.gpx`, `.gp` | Via alphaTab. Repeats and tempo changes played out. No audio of its own: the player can add the recording ([song-audio.md](../../docs/song-audio.md)) |
| MusicXML | `.musicxml`, `.mxl`, `.xml` | Via alphaTab. Needs tablature (string and fret per note) |
| AlphaTex | `.atex`, `.alphatex` | alphaTab's text format, handy for writing test charts |
| RB3 Pro Guitar/Bass | `notes.mid` in a song folder | Expert chart (22-fret version preferred). `song.ini` gives metadata and tuning, `song.ogg` the audio |

## Using it

- **Song folders:** `~/Music/RiffRind/Songs` is always scanned, plus a Steam Rocksmith 2014 `dlc` folder if one exists and any folders added under Songs → Song folders.
- **Keys:** create `~/.config/CheeseHub/RiffRind/rocksmith-keys.json`:
  ```json
  { "psarc": "64 hex digits", "sngPc": "64 hex digits", "sngMac": "64 hex digits (only for Mac files)" }
  ```
  Then press **Rescan**. Archives that failed for missing keys are imported now.
- **The list** is searchable. Selecting a song imports it and shows:
  - tracks with tuning names, note/chord/bend counts, techniques and difficulty levels;
  - sections and tempo;
  - **Check audio**, which decodes the whole audio and reports its format, length and peak.
- **Rescan** imports new and changed files. Shift + Rescan imports everything again. Files that fail are listed under "N file(s) couldn't be imported".

## Pieces

| Where | What |
|---|---|
| `src/RiffRind.Songs/Song.cs`, `SongTiming.cs` | The model; tempo and meter derived from beats |
| `Rocksmith/Psarc.cs`, `RsCrypto.cs`, `RocksmithKeys.cs` | PSARC archives, AES-CFB/CTR, the key file |
| `Rocksmith/Sng.cs`, `RocksmithXml.cs`, `RocksmithConvert.cs`, `RocksmithImporter.cs` | SNG and XML into one intermediate, then into tracks; manifests for metadata |
| `Audio/WemToOgg.cs`, `AudioReader.cs` | Wwise Vorbis → Ogg (ww2ogg port), streaming readers for Ogg, `.wem` and WAV |
| `Import/AlphaTabImporter.cs` | Guitar Pro, MusicXML, AlphaTex |
| `Import/Midi.cs`, `Import/Rb3Importer.cs` | MIDI reader, RB3 Pro Guitar/Bass |
| `Library/SongImporter.cs`, `Library/SongLibrary.cs` | Format detection, background scan, cache `~/.config/CheeseHub/RiffRind/library.json` |
| `src/RiffRind.App/SongsPanel.cs` | The Songs tab |
| `third_party/ww2ogg/` | Codebook library + license (BSD 3-clause) |

## Tests

`tests/RiffRind.Songs.Tests` (26):

- **Rocksmith:**
  - the XML chart converts (full chart from per-phrase levels, chords with per-string techniques, bends, hand positions, tones);
  - the SNG binary round-trips to the same track;
  - PSARC files are built in the real layout, encrypted with random keys: blocks (compressed, stored, full, false zlib headers), manifests, audio choice;
  - wrong and missing keys give clear errors.
- **Audio:**
  - a generated Vorbis file is packed the way Wwise does (both packet forms, inline and library codebooks);
  - converted back, it decodes bit for bit; seeking works;
  - WAV reading.
- **alphaTab:**
  - an AlphaTex chart with repeats, a tempo change, a tie, a bend, a slide, chords and a bass;
  - the same chart exported as a Guitar Pro 7 file imports identically;
  - a MusicXML tab.
- **RB3:** a MIDI file with tempo changes, sections, techniques, chords and hand positions, plus song.ini tuning.
- **Library:** every format in one folder tree, key-less archives retried once keys arrive, cache, changed and deleted files.

## Verified

By the user, 2026-11-16:

- **A real CDLC** (`_p.psarc`): four arrangements, 26 difficulty levels, techniques, sections; its `.wem` audio decoded in full (4:26, 1.2 s).
- **A Guitar Pro 4 file:** six tracks, sections, tempo changes.

## Not verified yet

- Real RB3 customs; MusicXML exported by other programs.
- `songs.psarc` audio (several songs per archive): not implemented.
