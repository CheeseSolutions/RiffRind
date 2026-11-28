using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Learn;

/// <summary>A value put into a text where it says <c>{Name}</c> ("the {low} string").</summary>
public readonly record struct TextArg(string Name, string Value);

/// <summary>
/// A text of a lesson: a key of the string table (the English words are defined where the lesson is written, see
/// <see cref="LessonBuilder.T"/>) and the values for its placeholders, worked out for the player's instrument.
/// </summary>
public readonly record struct Text(string Key, TextArg[]? Args = null)
{
    public bool IsEmpty => Key is null || Key.Length == 0;

    /// <summary>The words of <paramref name="template"/> (the table's entry for <see cref="Key"/>) with the placeholders filled in.</summary>
    public string Fill(string template)
    {
        if (Args is not { Length: > 0 } args) return template;
        foreach (var a in args) template = template.Replace("{" + a.Name + "}", a.Value, StringComparison.Ordinal);
        return template;
    }
}

/// <summary>
/// Who a lesson is built for: the instrument on the player's gear, its tuning (open pitches, lowest string first) and
/// the player's hand. Every position, name and exercise is worked out from it, not written down.
/// </summary>
public sealed record LessonContext(Instrument Instrument, int[] Tuning, bool LeftHanded = false)
{
    public static LessonContext Standard { get; } = new(Instrument.Guitar, [40, 45, 50, 55, 59, 64]);

    public int Strings => Tuning.Length;
    /// <summary>The highest-pitched string (the thinnest).</summary>
    public int Highest => Tuning.Length - 1;
    public bool IsBass => Instrument == Instrument.Bass;
    public int Pitch(int s, int fret) => Tuning[s] + fret;
    /// <summary>A string's name: its open note ("E", "A").</summary>
    public string StringName(int s) => Notes.PitchClass(Tuning[s], signs: true);
    /// <summary>A note's name without the octave ("F♯").</summary>
    public string NoteName(int s, int fret, bool flats = false) => Notes.PitchClass(Pitch(s, fret), flats, signs: true);
    /// <summary>The instrument's word in a text ("guitar", "bass").</summary>
    public string InstrumentWord => IsBass ? "bass" : "guitar";
    /// <summary>The first fret at or above <paramref name="from"/> where string <paramref name="s"/> sounds pitch class <paramref name="pitchClass"/>.</summary>
    public int FretOf(int s, int pitchClass, int from = 0)
    {
        for (var f = from; f < from + 12; f++)
            if (((Pitch(s, f) - pitchClass) % 12 + 12) % 12 == 0) return f;
        return from;
    }
}

/// <summary>How the views must look for a lesson's exercise, whatever the profile says (docs/learn.md §1); null leaves the profile's choice.</summary>
public sealed record LessonView
{
    public static LessonView None { get; } = new();

    public bool? FretNumbers { get; init; }
    public bool? FingerNumbers { get; init; }
    public bool? GhostHands { get; init; }
    public bool? ScalePositions { get; init; }
    /// <summary>Chord names and keys (and with <see cref="Numerals"/> the degrees).</summary>
    public bool? Theory { get; init; }
    public bool? Numerals { get; init; }
    /// <summary>Show the tab under the highway.</summary>
    public bool? Tab { get; init; }

    public bool ForcesAnything => FretNumbers is not null || FingerNumbers is not null || GhostHands is not null
        || ScalePositions is not null || Theory is not null || Numerals is not null || Tab is not null;
}

/// <summary>A chart to watch or play: a song made for the lesson, and how it must be shown.</summary>
public sealed record Exercise(Song Song, LessonView View)
{
    /// <summary>When the first note comes (after the count-in), in chart seconds.</summary>
    public double FirstNote => Song.Tracks[0].Notes.Count > 0 ? Song.Tracks[0].Notes[0].Time : 0;
    /// <summary>When the last note has rung, in chart seconds.</summary>
    public double End => Song.Length;
}

/// <summary>A step of a lesson, done in order. Every step has a title and words; the kinds add what is done.</summary>
public abstract record Step(Text Title, Text Body);

/// <summary>An idea to read, with a figure that can sound.</summary>
public sealed record ReadStep(Text Title, Text Body, Figure? Figure) : Step(Title, Body);

/// <summary>A chart played for the player (a synthesized guitar through their tone), to watch and listen to.</summary>
public sealed record WatchStep(Text Title, Text Body, Exercise Exercise) : Step(Title, Body);

/// <summary>A chart for the player to play, judged; passed at <see cref="Pass"/> (0–1) of its notes.</summary>
public sealed record TryStep(Text Title, Text Body, Exercise Exercise, double Pass = 0.8) : Step(Title, Body);

/// <summary>A tool of the app used as part of the lesson (tuning up).</summary>
public sealed record ToolStep(Text Title, Text Body, LessonTool Tool) : Step(Title, Body);

public enum LessonTool { Tuner }

/// <summary>A picture beside a step's words. <see cref="Sound"/>: what it sounds like (played on Confirm), or null.</summary>
public abstract record Figure(Song? Sound);

public enum DotKind { Note, Root, Dim }

/// <summary>A finger on the neck: string (0 lowest), fret (0 open), and what is written on it (a note, a finger, a fret).</summary>
public readonly record struct FigureDot(int String, int Fret, string Label, DotKind Kind = DotKind.Note);

/// <summary>
/// The neck from the nut to <see cref="Frets"/> with dots on it. <see cref="StringNames"/>: the open strings' notes on
/// the pegs. <see cref="Lit"/>: strings drawn brighter (null: all alike).
/// </summary>
public sealed record NeckFigure(int Frets, IReadOnlyList<FigureDot> Dots, bool StringNames = true, IReadOnlyList<int>? Lit = null, Song? Sound = null) : Figure(Sound);

/// <summary>A line of tab: one note per column, read left to right; the highest string is the top line.</summary>
public sealed record TabFigure(IReadOnlyList<(int String, int Fret)> Columns, Song? Sound = null) : Figure(Sound);

/// <summary>A lesson as it is played: its steps for one player's instrument.</summary>
public sealed record LessonPlan(string Id, IReadOnlyList<Step> Steps);
