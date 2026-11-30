using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using System.Globalization;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Formats.Rb3;

/// <summary>
/// Rock Band 3 Pro Guitar/Bass charts: a MIDI file (notes.mid) with "PART REAL_GUITAR[_22]" and "PART REAL_BASS[_22]"
/// tracks, as in RB3 customs and Clone Hero/YARG song folders. Expert difficulty becomes the chart; song.ini next to it
/// gives title, artist, tuning offsets; song.ogg the audio. Layout per the C3/RBN authoring documentation.
/// </summary>
public static class Rb3Importer
{
    private const int ExpertLow = 96; // lanes 96–101: low string to high string; velocity − 100 = fret
    private const int HammerOnMarker = 102, SlideMarker = 103, ArpeggioMarker = 104, HandPositionMarker = 108;

    public static Song Import(string path, List<string> warnings)
    {
        var midi = MidiFile.Parse(File.ReadAllBytes(path));
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var ini = ReadIni(Path.Combine(folder, "song.ini"));
        var clock = new MidiClock(midi);

        var song = new Song
        {
            Info = new SongInfo
            {
                Title = ini.GetValueOrDefault("name", Path.GetFileName(folder)),
                Artist = ini.GetValueOrDefault("artist", ""),
                Album = ini.GetValueOrDefault("album", ""),
                Year = int.TryParse(ini.GetValueOrDefault("year", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ? y : 0,
                Charter = ini.GetValueOrDefault("charter", ini.GetValueOrDefault("frets", "")),
                Format = "rb3", SourcePath = path,
            },
            Tempos = [.. clock.Tempos],
        };

        var signatures = midi.Tracks.SelectMany(t => t.Meta).Where(m => m.Type == 0x58 && m.Data.Length >= 2)
            .Select(m => (m.Tick, Num: (int)m.Data[0], Den: 1 << m.Data[1])).OrderBy(s => s.Tick).ToList();
        if (signatures.Count == 0 || signatures[0].Tick > 0) signatures.Insert(0, (0, 4, 4));
        song.TimeSignatures = [.. signatures.Select(s => new TimeSignature(clock.Seconds(s.Tick), s.Num, s.Den))];

        long lastTick = midi.Tracks.SelectMany(t => t.Events).Select(e => e.Tick).DefaultIfEmpty().Max();
        if (midi.Tracks.FirstOrDefault(t => t.Name == "EVENTS") is { } events)
        {
            if (events.Meta.FirstOrDefault(m => m.Text.Trim() == "[end]") is { Data: not null } endEvent && endEvent.Tick > 0) lastTick = endEvent.Tick;
            var sections = events.Meta.Where(m => m.Type is 0x01 or 0x05 or 0x06)
                .Select(m => (m.Tick, Text: m.Text.Trim()))
                .Where(m => m.Text.StartsWith("[section ", StringComparison.Ordinal) || m.Text.StartsWith("[prc_", StringComparison.Ordinal))
                .ToList();
            for (var i = 0; i < sections.Count; i++)
            {
                var raw = sections[i].Text.Trim('[', ']');
                raw = raw.StartsWith("section ", StringComparison.Ordinal) ? raw[8..] : raw[4..];
                var name = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw.Replace('_', ' ').Trim());
                var end = i + 1 < sections.Count ? sections[i + 1].Tick : lastTick;
                song.Sections.Add(new Section(name, clock.Seconds(sections[i].Tick), clock.Seconds(end)));
            }
        }

        // Beats: the BEAT track if there is one (12 = downbeat, 13 = other beats), else from the time signatures.
        if (midi.Tracks.FirstOrDefault(t => t.Name == "BEAT") is { } beat && beat.Events.Any(e => e.On))
        {
            var measure = 0;
            foreach (var e in beat.Events.Where(e => e.On && e.Key is 12 or 13).OrderBy(e => e.Tick))
                song.Beats.Add(new Beat(clock.Seconds(e.Tick), e.Key == 12 ? ++measure : -1));
        }
        else
        {
            var measure = 0;
            for (var s = 0; s < signatures.Count; s++)
            {
                var step = midi.Division * 4L / signatures[s].Den;
                var until = s + 1 < signatures.Count ? signatures[s + 1].Tick : lastTick + 1;
                for (long tick = signatures[s].Tick, k = 0; tick < until; tick += step, k++)
                    song.Beats.Add(new Beat(clock.Seconds(tick), k % signatures[s].Num == 0 ? ++measure : -1));
            }
        }

        foreach (var (prefix, bass) in new[] { ("PART REAL_GUITAR", false), ("PART REAL_BASS", true) })
        {
            // The 22-fret chart is the real-instrument one; the 17-fret version is for the Mustang controller.
            var track = midi.Tracks.FirstOrDefault(t => t.Name == prefix + "_22") ?? midi.Tracks.FirstOrDefault(t => t.Name == prefix);
            if (track is null) continue;
            var tuningKey = bass ? "real_bass_tuning" : "real_guitar_tuning";
            var converted = ConvertTrack(track, clock, midi.Division, bass, Offsets(ini.GetValueOrDefault(tuningKey, "")));
            if (converted.Notes.Count == 0) { warnings.Add($"{track.Name} has no expert notes"); continue; }
            song.Parts.Add(converted);
        }
        if (song.Parts.Count == 0) warnings.Add("no Pro Guitar or Pro Bass part (PART REAL_GUITAR / PART REAL_BASS)");

        var audio = Path.Combine(folder, "song.ogg");
        if (File.Exists(audio)) song.Audio = new SongAudio { Format = "ogg", Name = audio, Open = () => File.OpenRead(audio) };
        else if (Directory.EnumerateFiles(folder, "*.ogg").Any()) warnings.Add("the audio is split into stems; only song.ogg is played for now");
        song.Info = song.Info with { Length = clock.Seconds(lastTick) };
        song.CoverStart();
        return song;
    }

    private static GuitarPart ConvertTrack(MidiTrack track, MidiClock clock, int division, bool bass, int[] offsets)
    {
        var strings = bass ? 4 : 6;
        var standard = TuningPresets.StandardPitches(bass ? Instrument.Bass : Instrument.Guitar, strings);
        var result = new GuitarPart
        {
            Name = bass ? "Pro Bass" : "Pro Guitar",
            Role = bass ? PartRole.Bass : PartRole.Combo,
            Instrument = bass ? Instrument.Bass : Instrument.Guitar,
            Tuning = [.. standard.Select((p, i) => p + (i < offsets.Length ? offsets[i] : 0))],
        };

        // Pair note ons with offs per key and channel.
        var spans = new List<(long Start, long End, int Channel, int Key, int Velocity)>();
        var open = new Dictionary<(int, int), (long Tick, int Velocity)>();
        foreach (var e in track.Events.OrderBy(e => e.Tick).ThenBy(e => e.On ? 1 : 0))
        {
            if (e.On) open[(e.Channel, e.Key)] = (e.Tick, e.Velocity);
            else if (open.Remove((e.Channel, e.Key), out var start)) spans.Add((start.Tick, e.Tick, e.Channel, e.Key, start.Velocity));
        }
        bool Marked(int key, long tick) => spans.Any(s => s.Key == key && s.Start <= tick && tick < Math.Max(s.End, s.Start + 1));

        var lastFret = new int[6];
        var notes = new List<GuitarNote>();
        foreach (var s in spans.Where(s => s.Key >= ExpertLow && s.Key < ExpertLow + 6).OrderBy(s => s.Start).ThenBy(s => s.Key))
        {
            // Bass charts use the lowest four lanes.
            var str = s.Key - ExpertLow;
            if (str >= strings) continue;
            var fret = Math.Clamp(s.Velocity - 100, 0, 24);
            var t = s.Channel switch
            {
                1 => Technique.Ghost,
                3 => Technique.Mute,
                4 => Technique.Tap,
                5 => Technique.Harmonic,
                6 => Technique.PinchHarmonic,
                _ => Technique.None,
            };
            if (Marked(HammerOnMarker, s.Start)) t |= fret >= lastFret[str] ? Technique.HammerOn : Technique.PullOff;
            if (Marked(ArpeggioMarker, s.Start)) t |= Technique.Arpeggio;
            var start = clock.Seconds(s.Start);
            // Short notes are plain hits; RB charts sustains only from about an eighth note on.
            var sustain = s.End - s.Start >= division / 2 ? clock.Seconds(s.End) - start : 0;
            notes.Add(new GuitarNote(start, str, fret)
            {
                Sustain = sustain,
                Techniques = t,
                UnpitchedSlideTo = Marked(SlideMarker, s.Start) && sustain > 0 ? Math.Max(1, fret - 3) : -1,
                MaxBend = s.Channel == 2 ? 2 : 0,
            });
            lastFret[str] = fret;
        }

        // Notes struck together form chords.
        foreach (var group in notes.Select((n, i) => (n, i)).GroupBy(x => x.n.Time).Where(g => g.Count() >= 2))
        {
            var frets = Enumerable.Repeat(-1, strings).ToArray();
            foreach (var (n, _) in group) frets[n.String] = n.Fret;
            var shape = result.Shapes.FindIndex(sh => sh.Frets.SequenceEqual(frets));
            if (shape < 0) { shape = result.Shapes.Count; result.Shapes.Add(new ChordShape("", frets, Enumerable.Repeat(-1, strings).ToArray())); }
            var chord = result.Chords.Count;
            result.Chords.Add(new Chord(group.Key, shape, ChordStyle.None, group.Max(x => x.n.Sustain)));
            foreach (var (n, i) in group) notes[i] = n with { Chord = chord, Techniques = n.Techniques | Technique.ChordNote };
        }
        result.Notes = notes;
        result.HandPositions = [.. spans.Where(s => s.Key == HandPositionMarker).OrderBy(s => s.Start)
            .Select(s => new HandPosition(clock.Seconds(s.Start), Math.Max(1, s.Velocity - 100), 4))];
        return result;
    }

    /// <summary>"0 0 0 0 0 0" or "(0 -2 0 0 0 0)": semitone offsets per string from standard, low to high.</summary>
    private static int[] Offsets(string text) =>
        [.. text.Trim('(', ')', ' ').Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)];

    private static Dictionary<string, string> ReadIni(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return result;
        foreach (var line in File.ReadLines(path))
        {
            var eq = line.IndexOf('=');
            if (eq <= 0 || line.TrimStart().StartsWith('[') || line.TrimStart().StartsWith(';')) continue;
            result[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return result;
    }
}
