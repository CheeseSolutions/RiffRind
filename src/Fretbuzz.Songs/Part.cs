using Fretbuzz.Music;
using Fretbuzz.Songs.Sync;

namespace Fretbuzz.Songs;

public enum PartRole { Lead, Rhythm, Bass, Combo, Other, Keys }

/// <summary>A scale given with a part: its root (pitch class, 0 = C) and the scale.</summary>
public sealed record PartScale(int Root, Scale Scale);

/// <summary>
/// One playable part of a song, whatever plays it: what it is called, its instrument, its tones, its sections and
/// its difficulty phrases. The notes are the instrument's own (<see cref="Guitar.GuitarPart"/>: strings and frets).
/// </summary>
public abstract class Part
{
    /// <summary>Notes this close (one's start to another's) are struck together: one chord, one event. The one
    /// window for everything that groups notes by when they start (charts, hands, judging, the synth).</summary>
    public const double Together = 0.002;

    /// <summary>Whether a note starting at <paramref name="other"/> is struck with one starting at <paramref name="first"/>.</summary>
    public static bool StruckTogether(double first, double other) => Math.Abs(other - first) <= Together;

    public string Name { get; set; } = "";
    public PartRole Role { get; set; }
    public Instrument Instrument { get; set; } = Instrument.Guitar;
    /// <summary>Pitch offset of the whole part in cents from A=440 (Rocksmith's cent offset; 0 for most songs).</summary>
    public double CentOffset { get; set; }
    /// <summary>A secondary part (alternate/bonus arrangement).</summary>
    public bool IsAlternate { get; set; }
    /// <summary>
    /// The scale the part is written in, when its maker says (a lesson's exercise): its passages are named by it instead
    /// of the scale found in their notes. Null for songs.
    /// </summary>
    public PartScale? Scale { get; set; }
    /// <summary>The tone the part starts with (a Rocksmith tone name); empty when the source names none.</summary>
    public string BaseTone { get; set; } = "";
    /// <summary>Tone changes (Rocksmith tone names) over time.</summary>
    public List<ToneChange> Tones { get; set; } = [];
    /// <summary>
    /// What the chart says its tones are made of, by tone name (a Rocksmith tone's gear, translated to Fretbuzz
    /// effects); empty when the source only names its tones or has none.
    /// </summary>
    public List<SongTone> ToneDefinitions { get; set; } = [];
    /// <summary>
    /// The part's own sections where they differ from the song's (each Rocksmith arrangement has its own: the rhythm
    /// part plays a "Verse" where the bass has "No guitar"); null to use <see cref="Song.Sections"/>.
    /// See <see cref="Song.SectionsOf"/>.
    /// </summary>
    public List<Section>? Sections { get; set; }

    /// <summary>Every tone the track names, the base tone first, each once.</summary>
    public IReadOnlyList<string> ToneNames
    {
        get
        {
            var names = new List<string>();
            if (BaseTone.Length > 0) names.Add(BaseTone);
            foreach (var t in Tones)
                if (t.Name.Length > 0 && !names.Contains(t.Name)) names.Add(t.Name);
            return names;
        }
    }

    /// <summary>The tone at <paramref name="time"/>: the last change at or before it, else the base tone ("" when there is none).</summary>
    public string ToneAt(double time)
    {
        var name = BaseTone;
        foreach (var t in Tones)
        {
            if (t.Time > time) break;
            name = t.Name;
        }
        return name;
    }
    /// <summary>Practice/difficulty phrases; dynamic difficulty works per phrase. Empty when the source has no levels.</summary>
    public List<Phrase> Phrases { get; set; } = [];

    /// <summary>How many notes the part has at full difficulty.</summary>
    public abstract int NoteCount { get; }
    /// <summary>When each note is struck, in time order.</summary>
    public abstract IEnumerable<double> NoteTimes { get; }
    /// <summary>When the first note is struck; null for a part without notes.</summary>
    public abstract double? Start { get; }
    /// <summary>When the last note has rung out (0 without notes).</summary>
    public abstract double End { get; }

    /// <summary>
    /// The notes as anything can hear them (<see cref="PartNote"/>), in the part's play order: by time, notes struck
    /// together in the instrument's order. Worked out on every call: keep the result.
    /// </summary>
    public abstract PartNote[] PitchNotes();
    /// <summary>The chords the chart names, in its order, as pitches (<see cref="PartChord"/>). Worked out on every call.</summary>
    public abstract PartChord[] PitchChords();

    /// <summary>A copy with every time moved onto added music (<see cref="SongRetimer"/>).</summary>
    public abstract Part Retimed(Retiming to);

    /// <summary>Copies what every part has into <paramref name="copy"/>, retimed: for <see cref="Retimed"/>.</summary>
    protected T RetimedInto<T>(T copy, Retiming to) where T : Part
    {
        copy.Name = Name;
        copy.Role = Role;
        copy.Instrument = Instrument;
        copy.CentOffset = CentOffset;
        copy.IsAlternate = IsAlternate;
        copy.Scale = Scale;
        copy.BaseTone = BaseTone;
        copy.ToneDefinitions = ToneDefinitions;
        copy.Sections = Sections is null ? null : [.. Sections.Select(s => s with { Start = to.Time(s.Start), End = to.Time(s.End) })];
        copy.Tones = [.. Tones.Select(t => t with { Time = to.Time(t.Time) })];
        copy.Phrases = [.. Phrases.Select(p => p with { Start = to.Time(p.Start), End = to.Time(p.End) })];
        return copy;
    }
}

/// <summary>A point of a bend: <see cref="Time"/> in seconds from the song start, <see cref="Semitones"/> above the fretted pitch.</summary>
public readonly record struct BendPoint(double Time, double Semitones);

public readonly record struct ToneChange(double Time, string Name);

/// <summary>
/// A tone as a chart describes it: effect blocks in signal order. <see cref="SongToneBlock.Type"/> and the parameter
/// ids are those of Fretbuzz's built-in effects (as a stored chain names them), values in the effects' own units.
/// </summary>
public sealed record SongTone(string Name, IReadOnlyList<SongToneBlock> Blocks);

/// <param name="Source">What the block stands for in the chart (a Rocksmith gear key), for display.</param>
public sealed record SongToneBlock(string Type, IReadOnlyDictionary<string, float> Params, string Source);

/// <summary>A phrase occurrence: dynamic difficulty raises or lowers <see cref="MaxLevel"/> phrase by phrase.</summary>
public sealed record Phrase(string Name, double Start, double End, int MaxLevel, bool IsSolo = false);
