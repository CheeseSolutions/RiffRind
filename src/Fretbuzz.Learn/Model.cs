using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Learn;

/// <summary>A value put into a text where it says <c>{Name}</c> ("the {low} string").</summary>
public readonly record struct TextArg(string Name, string Value);

/// <summary>
/// A text of a lesson: a key of the string table (the English words are defined where the lesson is written, see
/// <see cref="LessonBuilder.T"/>) and the values for its placeholders, worked out for the player's instrument.
/// </summary>
public readonly record struct Text(string Key, TextArg[]? Args = null, string? Literal = null)
{
    public bool IsEmpty => (Key is null || Key.Length == 0) && Literal is null;

    /// <summary>Words that are the same in every language (a note's name, a number): shown as they are.</summary>
    public static Text Of(string literal) => new("", null, literal);

    /// <summary>The words of <paramref name="template"/> (the table's entry for <see cref="Key"/>) with the placeholders filled in.</summary>
    public string Fill(string template)
    {
        if (Literal is not null) return Literal;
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
    /// <summary>
    /// How often the player missed each kind of question (<see cref="Question.Kind"/> → 0 to 1): a unit review asks more
    /// of what went wrong. Empty when nothing is known.
    /// </summary>
    public IReadOnlyDictionary<string, double> Misses { get; init; } = new Dictionary<string, double>();

    public static LessonContext Standard { get; } = new(Instrument.Guitar, TuningPresets.StandardPitches(Instrument.Guitar, 6));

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
    /// <summary>The tuning as the theory code takes it.</summary>
    public Tuning AsTuning => new("lesson", Instrument, Tuning);
    /// <summary>
    /// The lesson's chords as its hand plays them (<see cref="ChordVocabulary"/>): set for each lesson while it is
    /// built, null elsewhere.
    /// </summary>
    public ChordVocabulary? Chords { get; init; }

    /// <summary>
    /// How chord <paramref name="chord"/> is fingered here: the <paramref name="index"/>-th easiest way, or null when
    /// there is none. The easiest one with the fingers the lesson's changes want (<see cref="Chords"/>).
    /// </summary>
    public ChordFingering? Fingering(ChordSymbol chord, int index = 0)
    {
        var all = ChordFingerings.For(chord, AsTuning, index + 1);
        if (index >= all.Count) return null;
        return index == 0 && Chords is { } chords ? chords.Finger(all[0]) : all[index];
    }
    /// <summary>Where pitch class <paramref name="pitchClass"/> is lowest on the neck within the first frets, as (string, fret): a bass's root.</summary>
    public (int String, int Fret) Lowest(int pitchClass, int maxFret = 7)
    {
        for (var s = 0; s < Strings; s++)
        {
            var f = FretOf(s, pitchClass);
            if (f <= maxFret) return (s, f);
        }
        return (0, FretOf(0, pitchClass));
    }
    /// <summary>The octave of (<paramref name="s"/>, <paramref name="fret"/>) two strings up, or null when there is no such string or it lies below the nut.</summary>
    public (int String, int Fret)? OctaveUp(int s, int fret)
    {
        if (s + 2 > Highest) return null;
        var f = Pitch(s, fret) + 12 - Tuning[s + 2];
        return f >= 0 ? (s + 2, f) : null;
    }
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
    /// <summary>Degrees on the scale outlines ("1", "♭3").</summary>
    public bool? ScaleDegrees { get; init; }
    /// <summary>The notes are hidden (transcribing by ear): the highway shows the neck and the beat only.</summary>
    public bool? HideNotes { get; init; }

    public bool ForcesAnything => FretNumbers is not null || FingerNumbers is not null || GhostHands is not null
        || ScalePositions is not null || Theory is not null || Numerals is not null || Tab is not null
        || ScaleDegrees is not null || HideNotes is not null;
}

/// <summary>
/// A chart to watch or play: a song made for the lesson, and how it must be shown. <see cref="Backing"/>: chords or a
/// drone played under it (not judged), on the synthesized guitar.
/// </summary>
public sealed record Exercise(Song Song, LessonView View, GuitarPart? Backing = null)
{
    /// <summary>When the first note comes (after the count-in), in chart seconds.</summary>
    public double FirstNote => Song.Parts[0].Start ?? 0;
    /// <summary>When the last note has rung, in chart seconds.</summary>
    public double End => Song.Length;
}

/// <summary>A step of a lesson, done in order. Every step has a title and words; the kinds add what is done.</summary>
public abstract record Step(Text Title, Text Body)
{
    /// <summary>A try or a quiz passes from this share right unless it says otherwise.</summary>
    public const double DefaultPass = 0.8;
}

/// <summary>An idea to read, with a figure that can sound.</summary>
public sealed record ReadStep(Text Title, Text Body, Figure? Figure) : Step(Title, Body);

/// <summary>A chart played for the player (a synthesized guitar through their tone), to watch and listen to.</summary>
public sealed record WatchStep(Text Title, Text Body, Exercise Exercise) : Step(Title, Body);

/// <summary>
/// Sounds to compare by ear: a technique done right and its usual mistakes (docs/learn.md §6), played through the
/// player's tone, each on a button.
/// </summary>
public sealed record ListenStep(Text Title, Text Body, IReadOnlyList<Example> Examples, Figure? Figure = null) : Step(Title, Body);

/// <summary>One sound of a <see cref="ListenStep"/>: what it is, and whether it is the right way.</summary>
public sealed record Example(Text Label, Song Sound, bool Right);

/// <summary>A chart for the player to play, judged; passed at <see cref="Pass"/> (0–1) of its notes.</summary>
public sealed record TryStep(Text Title, Text Body, Exercise Exercise, double Pass = Step.DefaultPass) : Step(Title, Body);

/// <summary>Questions to answer by playing or choosing, made up anew each time; passed at <see cref="Pass"/> of them right the first time.</summary>
public sealed record QuizStep(Text Title, Text Body, Quiz Quiz, double Pass = Step.DefaultPass) : Step(Title, Body);

/// <summary><see cref="Count"/> questions, each made by <see cref="Ask"/> from a random source and its number (0 first, so a quiz can grow harder).</summary>
public sealed record Quiz(int Count, Func<Random, int, Question> Ask);

/// <summary>
/// A question: what is asked, how it is answered, what it sounds like (played on Hear, and by itself once for an ear
/// question), a figure beside it, and words said after it is answered.
/// </summary>
public sealed record Question(Text Prompt, Answer Answer, Song? Sound = null, Figure? Figure = null, bool Ear = false)
{
    /// <summary>
    /// The kind of question, for the results kept per kind (docs/learn.md §8): the quiz step it comes from (its title's
    /// key). Null: the quiz step that asks it.
    /// </summary>
    public string? Kind { get; init; }

    /// <summary>
    /// What is shown once the answer is given away: a played note added to the question's neck (its gold root stays;
    /// a neck of its own when the question has none), a played chord in a box; null when the answer is a choice or
    /// has no place to show.
    /// </summary>
    public Figure? AnswerFigure()
    {
        switch (Answer)
        {
            case PlayNote { Where: { } at } note:
                var dot = new FigureDot(at.String, at.Fret, Music.Notes.PitchClass(note.Pitch, signs: true), DotKind.Answer);
                if (Figure is NeckFigure neck)
                    return neck with
                    {
                        Frets = Math.Max(neck.Frets, at.Fret + 2),
                        Dots = [.. neck.Dots, dot],
                        Lit = neck.Lit is null ? null : [.. neck.Lit.Append(at.String).Distinct()],
                        Sound = null,
                    };
                return new NeckFigure(Math.Max(5, at.Fret + 2), [dot], Lit: [at.String]);
            case PlayChord { Shape: { } shape } chord:
                return new ChordFigure([(chord.Chord.Name(), shape)]);
            default:
                return null;
        }
    }
}

public abstract record Answer;

/// <summary>Play a note: <see cref="Pitch"/> (MIDI), in any octave when <see cref="AnyOctave"/>. <see cref="Where"/>: shown after a wrong answer.</summary>
public sealed record PlayNote(int Pitch, bool AnyOctave, (int String, int Fret)? Where = null) : Answer;

/// <summary>Play a chord: <see cref="Chord"/>'s root and kind, any voicing anywhere on the neck. <see cref="Shape"/>: shown after a wrong answer.</summary>
public sealed record PlayChord(Music.ChordSymbol Chord, Music.Guitar.ChordFingering? Shape = null) : Answer;

/// <summary>Choose one of <see cref="Options"/>; <see cref="Correct"/> is the right one's index.</summary>
public sealed record Choose(IReadOnlyList<Text> Options, int Correct) : Answer;

/// <summary>
/// Places in the player's songs that use what the lesson taught (docs/learn.md §7): found by <see cref="Queries"/> in
/// the song index, opened in practice on that section with <see cref="View"/> forced.
/// <see cref="Plain"/>: how strongly sections that lean on other techniques rank lower (1 in the first units, where a
/// link should show the concept on its own; less as lessons get advanced).
/// </summary>
public sealed record CheckOutStep(Text Title, Text Body, IReadOnlyList<Index.LinkQuery> Queries, LessonView View, double Plain = 1) : Step(Title, Body)
{
    /// <summary>Only songs with their own audio (transcribing by ear needs the recording).</summary>
    public bool Audio { get; init; }
}

/// <summary>A tool of the app used as part of the lesson (tuning up).</summary>
public sealed record ToolStep(Text Title, Text Body, LessonTool Tool) : Step(Title, Body);

public enum LessonTool { Tuner }

/// <summary>A picture beside a step's words. <see cref="Sound"/>: what it sounds like (played on Confirm), or null.</summary>
public abstract record Figure(Song? Sound)
{
    /// <summary>
    /// Which mark of a figure sounds at <paramref name="now"/> seconds into its sound (−1: none): from its mark times,
    /// or one mark per attack (a chord's notes are one) when it has as many attacks as marks.
    /// </summary>
    public int Sounding(double now)
    {
        if (Sound is not { } sound) return -1;
        if (MarkTimes is { Count: > 0 } times)
        {
            var last = times.Count > 1 ? times[^1] - times[^2] : 1;
            for (var i = times.Count - 1; i >= 0; i--)
                if (now >= times[i]) return i == times.Count - 1 && now > times[i] + last ? -1 : i;
            return -1;
        }
        var notes = ((GuitarPart)sound.Parts[0]).Notes;
        var attacks = 0;
        for (var i = 0; i < notes.Count; i++) if (i == 0 || notes[i].Time > notes[i - 1].Time + 1e-6) attacks++;
        // Attacks past the marks (an interval's two notes played together at the end) light none.
        var marks = Marks;
        if (attacks < marks) return -1;
        var index = -1;
        for (var i = 0; i < notes.Count && notes[i].Time <= now; i++)
            if (i == 0 || notes[i].Time > notes[i - 1].Time + 1e-6) index++;
        return index < marks ? index : -1;
    }

    /// <summary>The marks a figure has, in the order its sound plays them (dots, columns, chords, struck notes).</summary>
    public int Marks => this switch
    {
        NeckFigure n => n.Dots.Count,
        TabFigure t => t.Columns.Count,
        ChordFigure c => c.Chords.Count,
        RhythmFigure r => r.Notes.Count(x => !x.Rest),
        KeyFigure k => k.Played?.Count ?? 0,
        ScaleFigure s => s.Notes.Count,
        _ => 0,
    };

    /// <summary>
    /// When each mark (dot, column, box, rhythm note) is heard, in seconds into <see cref="Sound"/>, when that isn't simply
    /// one mark per attack (an arpeggio, a rhythm against a pulse, a pattern played after another). Null: one per attack.
    /// </summary>
    public IReadOnlyList<double>? MarkTimes { get; init; }
}

/// <summary>Root: gold. Answer: a quiz's answer, white, so it stands apart from the question's notes.</summary>
public enum DotKind { Note, Root, Dim, Answer }

/// <summary>A finger on the neck: string (0 lowest), fret (0 open), and what is written on it (a note, a finger, a fret).</summary>
public readonly record struct FigureDot(int String, int Fret, string Label, DotKind Kind = DotKind.Note);

/// <summary>
/// The neck from the nut to <see cref="Frets"/> with dots on it. <see cref="StringNames"/>: the open strings' notes on
/// the pegs. <see cref="Lit"/>: strings drawn brighter (null: all alike).
/// </summary>
public sealed record NeckFigure(int Frets, IReadOnlyList<FigureDot> Dots, bool StringNames = true, IReadOnlyList<int>? Lit = null, Song? Sound = null) : Figure(Sound);

/// <summary>A line of tab: one note per column, read left to right; the highest string is the top line.</summary>
public sealed record TabFigure(IReadOnlyList<(int String, int Fret)> Columns, Song? Sound = null) : Figure(Sound);

/// <summary>Chord boxes side by side, named.</summary>
public sealed record ChordFigure(IReadOnlyList<(string Name, ChordFingering Shape)> Chords, Song? Sound = null) : Figure(Sound);

/// <summary>A note of a rhythm: where it starts and how long it lasts, in beats; a rest is silence of that length.</summary>
public readonly record struct RhythmNote(double Beat, double Length, bool Rest = false, Songs.Guitar.Stroke Stroke = Songs.Guitar.Stroke.Unknown);

/// <summary>A bar or two of rhythm on a beat grid, with the counting under it ("1 & 2 &").</summary>
public sealed record RhythmFigure(int BeatsPerBar, int Bars, IReadOnlyList<RhythmNote> Notes, int Subdivision = 2, Song? Sound = null) : Figure(Sound);

/// <summary>
/// The circle of fifths with <see cref="Key"/>'s chords lit and named by their numerals (majors outside, their relative
/// minors inside). <see cref="Played"/>: the chords the sound plays, in order (each lights as it sounds).
/// </summary>
public sealed record KeyFigure(MusicalKey Key, IReadOnlyList<ChordSymbol>? Played = null, Song? Sound = null) : Figure(Sound);

/// <summary>
/// A scale as a row of notes from the root to its octave, the degree under each and the step between them in half
/// steps (written W, H, or 1½).
/// </summary>
public sealed record ScaleFigure(IReadOnlyList<string> Notes, IReadOnlyList<string> Degrees, IReadOnlyList<int> Steps, Song? Sound = null) : Figure(Sound);

/// <summary>A lesson as it is played: its steps for one player's instrument.</summary>
public sealed record LessonPlan(string Id, IReadOnlyList<Step> Steps);

/// <summary>
/// A lesson's chords fingered as one hand plays them one after the other. The lesson is built once to learn which of
/// its chords follow which in its exercises (<see cref="Played"/>), then again with each chord's fingers chosen so
/// that those changes move as few fingers as possible (<see cref="ChordFingerings.Together"/>): every box, exercise
/// and ghost hand of the lesson then shows E to Em as the index lifting. Chords that never change into another keep
/// the chord book's fingers.
/// </summary>
public sealed class ChordVocabulary
{
    private readonly List<(object Chart, double Beat, int[] Frets)> _played = [];
    private Dictionary<int[], int[]>? _fingers;

    /// <summary>A chart played the chord <paramref name="frets"/> at <paramref name="beat"/>.</summary>
    public void Played(object chart, double beat, int[] frets)
    {
        if (_fingers is null) _played.Add((chart, beat, frets));
    }

    /// <summary>Whether a first build found changes to finger for.</summary>
    public bool HasChanges => Sequences().Any(s => s.Distinct(ChordFingerings.ByFrets).Skip(1).Any());

    /// <summary>Each chart's chords in the order it plays them.</summary>
    private IEnumerable<IEnumerable<int[]>> Sequences() => _played.GroupBy(p => p.Chart).Select(chart => chart.OrderBy(p => p.Beat).Select(p => p.Frets));

    /// <summary>Works the fingers out from what was played (after the first build): each change once, either way (an
    /// exercise repeating a change doesn't make an odd shape worth it).</summary>
    public void Settle() => _fingers = ChordFingerings.Settle(Sequences());

    /// <summary><paramref name="shape"/> with the lesson's fingers for it (itself when the lesson has none).</summary>
    public ChordFingering Finger(ChordFingering shape) =>
        _fingers is not null && _fingers.TryGetValue(shape.Frets, out var fingers) ? shape with { Fingers = fingers } : shape;
}
