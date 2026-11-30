using Fretbuzz.Music;

namespace Fretbuzz.Songs;

/// <summary>
/// A song in Fretbuzz's own terms: every importer (Rocksmith, Guitar Pro, MusicXML, RB3 MIDI) produces this.
/// Times are seconds from the start of the song's audio (or of the chart when there is no audio). A chart without
/// audio can get the user's own music: the library then hands out the song retimed to it (<see cref="Sync.AddedAudioFile"/>).
/// </summary>
public sealed class Song
{
    public SongInfo Info { get; set; } = new();
    /// <summary>Beats with their bar positions; the grid every view draws.</summary>
    public List<Beat> Beats { get; set; } = [];
    public List<TempoChange> Tempos { get; set; } = [];
    public List<TimeSignature> TimeSignatures { get; set; } = [];
    public List<Section> Sections { get; set; } = [];
    public List<Part> Parts { get; set; } = [];

    /// <summary>
    /// A song made in code (a lesson's chart, the demo) at one steady tempo: <paramref name="beats"/> beats of
    /// <paramref name="bpm"/> from 0, a bar every <paramref name="beatsPerBar"/> (bars numbered from 1), in /4.
    /// </summary>
    public static Song Steady(SongInfo info, Part track, double bpm, int beatsPerBar, int beats)
    {
        var song = new Song { Info = info, Parts = [track] };
        var secondsPerBeat = 60 / bpm;
        for (var b = 0; b < beats; b++) song.Beats.Add(new Beat(b * secondsPerBeat, b % beatsPerBar == 0 ? b / beatsPerBar + 1 : -1));
        song.Tempos.Add(new TempoChange(0, bpm));
        song.TimeSignatures.Add(new TimeSignature(0, beatsPerBar, 4));
        return song;
    }
    /// <summary>The words as they are sung, syllable by syllable, in time order; empty when the source has none.</summary>
    public List<Lyric> Lyrics { get; set; } = [];
    /// <summary>Where the backing audio comes from, if the source has any.</summary>
    public SongAudio? Audio { get; set; }

    /// <summary>
    /// Makes the sections start where the first note is: a chart that marks its first section after notes that are
    /// played (a Guitar Pro intro without a marker) gets an "Intro" in front, so practice can start from the top.
    /// Importers call it after filling the sections.
    /// </summary>
    public void CoverStart()
    {
        if (Sections.Count == 0) return;
        var first = double.MaxValue;
        foreach (var part in Parts)
            if (part.Start is { } start0) first = Math.Min(first, start0);
        var start = Sections[0].Start;
        if (first >= start - 0.01) return;
        var name = Sections.Exists(s => s.Name.Equals("Intro", StringComparison.OrdinalIgnoreCase)) ? "Start" : "Intro";
        Sections.Insert(0, new Section(name, Math.Min(0, first), start));
    }

    /// <summary>The sections of a part: its own (<see cref="Part.Sections"/>) or else the song's.</summary>
    public List<Section> SectionsOf(Part? track) => track?.Sections is { Count: > 0 } own ? own : Sections;

    /// <summary>The end of the last note, beat or section, or the declared length.</summary>
    public double Length => Math.Max(Info.Length, Math.Max(
        Beats.Count > 0 ? Beats[^1].Time : 0,
        Parts.Count > 0 ? Parts.Max(t => t.End) : 0));
}

public sealed record SongInfo
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Album { get; init; } = "";
    public int Year { get; init; }
    /// <summary>Seconds, as the source declares it (0: unknown).</summary>
    public double Length { get; init; }
    /// <summary>Where the song was imported from ("rocksmith", "guitarpro", "musicxml", "rb3").</summary>
    public string Format { get; init; } = "";
    /// <summary>The file it was imported from.</summary>
    public string SourcePath { get; init; } = "";
    /// <summary>Who charted it (CDLC author, Guitar Pro tab author).</summary>
    public string Charter { get; init; } = "";
}

/// <summary>A beat. <see cref="Measure"/> is the bar number on the first beat of a bar (from 1), otherwise -1.</summary>
public readonly record struct Beat(double Time, int Measure)
{
    public bool IsDownbeat => Measure >= 0;
}

/// <summary>
/// One sung syllable or word. <see cref="JoinsNext"/>: the next one continues the same word (no space between them);
/// <see cref="EndsLine"/>: the line ends after it.
/// </summary>
public readonly record struct Lyric(double Time, double Length, string Text, bool JoinsNext = false, bool EndsLine = false);

public readonly record struct TempoChange(double Time, double Bpm);

public readonly record struct TimeSignature(double Time, int Numerator, int Denominator);

/// <summary>A named part of the song ("Verse", "Chorus", "Solo").</summary>
public sealed record Section(string Name, double Start, double End);

/// <summary>The song's backing audio: a file, or a stream inside an archive (opened on demand).</summary>
public sealed class SongAudio
{
    /// <summary>What the stream contains ("ogg", "wem", "wav", "mp3").</summary>
    public required string Format { get; init; }
    /// <summary>A description for messages (file or archive entry).</summary>
    public required string Name { get; init; }
    public required Func<Stream> Open { get; init; }
    /// <summary>Seconds to add to chart times to get audio times (0 for Rocksmith, which times charts to the audio).</summary>
    public double Offset { get; init; }
    /// <summary>The user added this music to a chart that came without any (see <see cref="Sync.AddedAudio"/>).</summary>
    public bool Added { get; init; }
}
