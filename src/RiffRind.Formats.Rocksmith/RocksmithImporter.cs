using System.Text.Json;
using System.Text.Json.Nodes;
using RiffRind.Formats.Psarc;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Formats.Rocksmith;

/// <summary>
/// Imports Rocksmith 2014 PSARC archives (DLC, CDLC, the on-disc songs.psarc). Each song in the archive becomes a
/// <see cref="Song"/> with one track per guitar/bass arrangement; the vocals become the song's lyrics, show lights are skipped.
/// </summary>
public static class RocksmithImporter
{
    /// <summary>An arrangement's four tone slots in its manifest.</summary>
    private static readonly string[] ToneKeys = ["Tone_A", "Tone_B", "Tone_C", "Tone_D"];

    public static List<Song> Import(string path, RocksmithKeys keys, List<string> warnings)
    {
        using var archive = PsarcArchive.Open(path, keys.Psarc);
        return Import(archive, path, keys, warnings, () => PsarcArchive.Open(path, keys.Psarc));
    }

    /// <param name="reopen">Opens the archive again for reading the audio later (the song outlives this call).</param>
    internal static List<Song> Import(PsarcArchive archive, string path, RocksmithKeys keys, List<string> warnings, Func<PsarcArchive> reopen)
    {
        var manifests = archive.Entries
            .Where(e => e.Name.StartsWith("manifests/", StringComparison.OrdinalIgnoreCase) && e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(e => Stem(e.Name), e => e, StringComparer.OrdinalIgnoreCase);
        var sngs = archive.Entries.Where(e => e.Name.EndsWith(".sng", StringComparison.OrdinalIgnoreCase)).ToList();
        if (sngs.Count == 0) throw new InvalidDataException("the archive has no arrangements (.sng)");

        var songs = new Dictionary<string, (Song Song, List<(int Order, GuitarPart Track)> Tracks)>(StringComparer.OrdinalIgnoreCase);
        var lyrics = new List<(string SongKey, List<Lyric> Lyrics)>();
        foreach (var entry in sngs)
        {
            var stem = Stem(entry.Name);
            if (stem.EndsWith("_jvocals", StringComparison.OrdinalIgnoreCase) || stem.EndsWith("_showlights", StringComparison.OrdinalIgnoreCase)) continue;
            var attributes = manifests.TryGetValue(stem, out var m) ? ReadAttributes(archive.Read(m)) : null;
            var arrangement = (string?)attributes?["ArrangementName"] ?? Guess(stem);
            if (arrangement is "JVocals" or "ShowLights") continue;
            var vocals = arrangement == "Vocals" || stem.EndsWith("_vocals", StringComparison.OrdinalIgnoreCase);

            var mac = entry.Name.Contains("/macos/", StringComparison.OrdinalIgnoreCase);
            var key = mac ? keys.SngMac : keys.SngPc;
            if (vocals)
            {
                // The words: for the song's strip of lyrics, not a part to play. Without the key the song has none.
                if (key is null) continue;
                try
                {
                    var sung = Sng.Parse(Sng.Unpack(archive.Read(entry), key)).Vocals;
                    lyrics.Add(((string?)attributes?["SongKey"] ?? stem[..Math.Max(0, stem.LastIndexOf('_'))],
                        [.. sung.Select(v => RocksmithVocals.Lyric(v.Time, v.Length, v.Lyric))]));
                }
                catch (InvalidDataException) { } // the words are an extra: a song plays the same without them
                continue;
            }
            if (key is null)
            {
                warnings.Add($"{stem}: needs the \"{(mac ? "sngMac" : "sngPc")}\" key");
                continue;
            }
            Sng sng;
            try { sng = Sng.Parse(Sng.Unpack(archive.Read(entry), key)); }
            catch (InvalidDataException e)
            {
                warnings.Add($"{stem}: {e.Message}");
                continue;
            }

            var info = ArrangementInfo(attributes, arrangement, stem);
            var track = RocksmithConvert.ToPart(sng, info);
            track.Sections = RocksmithConvert.Sections(sng); // each arrangement has its own; see below
            track.ToneDefinitions = RocksmithTones.Read(attributes);
            var songKey = (string?)attributes?["SongKey"] ?? stem[..Math.Max(0, stem.LastIndexOf('_'))];
            if (!songs.TryGetValue(songKey, out var s))
            {
                var song = new Song
                {
                    Info = new SongInfo
                    {
                        Title = (string?)attributes?["SongName"] ?? songKey,
                        Artist = (string?)attributes?["ArtistName"] ?? "",
                        Album = (string?)attributes?["AlbumName"] ?? "",
                        Year = (int?)Number(attributes?["SongYear"]) ?? 0,
                        Length = Number(attributes?["SongLength"]) ?? sng.Metadata.SongLength,
                        Format = "rocksmith",
                        SourcePath = path,
                    },
                };
                RocksmithConvert.FillGrid(song, sng);
                s = (song, []);
                songs[songKey] = s;
            }
            var order = info.Role switch { PartRole.Lead => 0, PartRole.Rhythm => 1, PartRole.Combo => 2, PartRole.Bass => 3, _ => 4 } + (info.IsAlternate ? 10 : 0);
            s.Tracks.Add((order, track));
        }

        var result = new List<Song>();
        foreach (var (song, tracks) in songs.Values)
        {
            song.Parts = [.. tracks.OrderBy(t => t.Order).Select(t => t.Track)];
            // The song's sections are the main part's (lead first), not whichever arrangement the archive lists
            // first; a part keeps its own only where they differ.
            if (song.Parts.Count > 0 && song.Parts[0].Sections is { Count: > 0 } main) song.Sections = main;
            foreach (var t in song.Parts)
                if (t.Sections is null || t.Sections.Count == 0 || t.Sections.SequenceEqual(song.Sections)) t.Sections = null;
            // Its words: by the song's key, or the only words of an archive with one song.
            var words = lyrics.FirstOrDefault(l => songs.TryGetValue(l.SongKey, out var s) && ReferenceEquals(s.Song, song)).Lyrics
                ?? (songs.Count == 1 && lyrics.Count == 1 ? lyrics[0].Lyrics : null);
            if (words is not null) song.Lyrics = words;
            NameDuplicates(song.Parts);
            result.Add(song);
        }
        AttachAudio(archive, result, reopen, warnings);
        return result;
    }

    /// <summary>
    /// DLC archives hold one song: its audio is the larger .wem (the smaller one is the preview). Archives with several
    /// songs (songs.psarc) would need the sound banks to pair them; not done yet.
    /// </summary>
    private static void AttachAudio(PsarcArchive archive, List<Song> songs, Func<PsarcArchive> reopen, List<string> warnings)
    {
        var wems = archive.Entries.Where(e => e.Name.EndsWith(".wem", StringComparison.OrdinalIgnoreCase)).ToList();
        var windows = wems.Where(e => e.Name.Contains("/windows/", StringComparison.OrdinalIgnoreCase)).ToList();
        if (windows.Count > 0) wems = windows;
        if (wems.Count == 0 || songs.Count == 0) return;
        if (songs.Count > 1)
        {
            warnings.Add("archives with several songs are imported without audio for now");
            return;
        }
        var name = wems.MaxBy(e => e.Length)!.Name;
        songs[0].Audio = new SongAudio
        {
            Format = "wem",
            Name = name,
            Open = () =>
            {
                using var a = reopen();
                return a.OpenRead(a.Find(name)!);
            },
        };
    }

    private static void NameDuplicates(List<Part> tracks)
    {
        foreach (var group in tracks.GroupBy(t => t.Name).Where(g => g.Count() > 1))
        {
            var n = 1;
            foreach (var t in group.Skip(1)) t.Name = $"{t.Name} {++n}";
        }
    }

    private static string Stem(string name) => Path.GetFileNameWithoutExtension(name);

    private static string Guess(string stem)
    {
        var suffix = stem[(stem.LastIndexOf('_') + 1)..].ToLowerInvariant();
        return suffix switch
        {
            "lead" => "Lead",
            "rhythm" => "Rhythm",
            "bass" => "Bass",
            "combo" => "Combo",
            "vocals" => "Vocals",
            "showlights" => "ShowLights",
            _ => suffix.StartsWith("lead", StringComparison.Ordinal) ? "Lead" : suffix.StartsWith("rhythm", StringComparison.Ordinal) ? "Rhythm"
               : suffix.StartsWith("bass", StringComparison.Ordinal) ? "Bass" : "Combo",
        };
    }

    private static JsonObject? ReadAttributes(byte[] json)
    {
        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            // { "Entries": { "<id>": { "Attributes": { ... } } } }
            return (root?["Entries"] as JsonObject)?.Select(e => e.Value?["Attributes"] as JsonObject).FirstOrDefault(a => a is not null);
        }
        catch (JsonException) { return null; }
    }

    private static double? Number(JsonNode? node) => node is JsonValue v
        ? v.TryGetValue<double>(out var d) ? d : v.TryGetValue<string>(out var s) && double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : null
        : null;

    private static RsArrangementInfo ArrangementInfo(JsonObject? a, string arrangement, string stem)
    {
        var props = a?["ArrangementProperties"] as JsonObject;
        bool Prop(string name) => Number(props?[name]) is > 0;
        var isBass = Prop("pathBass") || arrangement.Equals("Bass", StringComparison.OrdinalIgnoreCase);
        var role = arrangement.ToLowerInvariant() switch
        {
            "bass" => PartRole.Bass,
            "lead" => PartRole.Lead,
            "rhythm" => PartRole.Rhythm,
            "combo" => PartRole.Combo,
            _ => isBass ? PartRole.Bass : Prop("pathLead") ? PartRole.Lead : Prop("pathRhythm") ? PartRole.Rhythm : PartRole.Other,
        };
        var tuning = a?["Tuning"] as JsonObject;
        var offsets = tuning is null ? [] : Enumerable.Range(0, 6).Select(i => (int)(Number(tuning[$"string{i}"]) ?? 0)).ToArray();
        var tones = ToneKeys.Select(t => (string?)a?[t] ?? "").ToArray();
        var alternate = Number(props?["represent"]) is 0 || Prop("bonusArr");
        return new RsArrangementInfo(arrangement, role, isBass, alternate, offsets, Number(a?["CentOffset"]) ?? 0,
            (int)(Number(a?["CapoFret"]) ?? 0), tones, (string?)a?["Tone_Base"] ?? "");
    }
}
