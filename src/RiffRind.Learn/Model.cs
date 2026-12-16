using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Learn;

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
/// Who a lesson is built for: the instrument on the player's gear. What every instrument's lessons need of it is here
/// (its word, its sounds, a chart written in pitches); what a kind of instrument adds is its own context (the guitar:
/// <see cref="Guitar.GuitarContext"/>, with the tuning and the hand, from which every position is worked out).
/// </summary>
public abstract record LessonContext(Instrument Instrument)
{
    /// <summary>
    /// How often the player missed each kind of question (<see cref="Question.Kind"/> → 0 to 1): a unit review asks more
    /// of what went wrong. Empty when nothing is known.
    /// </summary>
    public IReadOnlyDictionary<string, double> Misses { get; init; } = new Dictionary<string, double>();

    public InstrumentKind Kind => Instrument.Kind;
    /// <summary>The instrument's word in a text ("guitar", "bass").</summary>
    public abstract string InstrumentWord { get; }
    /// <summary>The instrument a lesson's sounds are made on: this one, unless chords would lose their notes on it (a bass: a standard guitar).</summary>
    public abstract LessonContext Sounds { get; }
    /// <summary>A pitch (MIDI) in the middle of what the sounds use: an ear question's notes start around it.</summary>
    public abstract int Comfortable { get; }
    /// <summary>A chart written for this instrument, with <paramref name="countInBars"/> bars of count-in.</summary>
    public abstract ChartBuilder Chart(double bpm, int beatsPerBar = 4, int countInBars = 1);
    /// <summary>A chart for a sound: no count-in.</summary>
    public ChartBuilder Phrase(double bpm, int beatsPerBar = 4) => Chart(bpm, beatsPerBar, countInBars: 0);
    /// <summary>Placeholders every text of a lesson may use: the instrument ({instrument}), and what its kind adds.</summary>
    public virtual TextArg[] Words() => [new("instrument", InstrumentWord)];
    /// <summary>The steps <paramref name="steps"/> writes for a context: for this one, or as this kind of instrument needs them built.</summary>
    public virtual IReadOnlyList<Step> Build(Func<LessonContext, IReadOnlyList<Step>> steps) => steps(this);
    /// <summary>
    /// Whether a part of a song (<paramref name="part"/>, from the index) is one this instrument plays, and how near
    /// it is to how the instrument is set up; null: not this instrument's.
    /// </summary>
    public abstract PartFit? Fit(Index.PartFacts part);
}

/// <summary>How a song's part suits a player's instrument: playable as it is set up, or nearly (one string apart). <see cref="Chords"/>: it plays the part's chords as chords.</summary>
public readonly record struct PartFit(bool AsSetUp, bool Nearly, bool Chords);

/// <summary>How the views must look for a lesson's exercise, whatever the profile says (docs/learn.md §1); null leaves the profile's choice.</summary>
public sealed record LessonView
{
    public static LessonView None { get; } = new();

    public bool? FretNumbers { get; init; }
    public bool? FingerNumbers { get; init; }
    /// <summary>The picking hand's strokes and plucking fingers at the ghost hand.</summary>
    public bool? PluckMarks { get; init; }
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

    public bool ForcesAnything => FretNumbers is not null || FingerNumbers is not null || GhostHands is not null || PluckMarks is not null
        || ScalePositions is not null || Theory is not null || Numerals is not null || Tab is not null
        || ScaleDegrees is not null || HideNotes is not null;
}

/// <summary>
/// A chart to watch or play: a song made for the lesson, and how it must be shown. <see cref="Backing"/>: chords or a
/// drone played under it (not judged), on the synthesized instrument.
/// </summary>
public sealed record Exercise(Song Song, LessonView View, Part? Backing = null)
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
                {
                    return neck with
                    {
                        Frets = Math.Max(neck.Frets, at.Fret + 2),
                        Dots = [.. neck.Dots, dot],
                        Lit = neck.Lit is null ? null : [.. neck.Lit.Append(at.String).Distinct()],
                        Sound = null,
                    };
                }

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
        // (Any instrument's sound: only when its notes are struck matters here.)
        var attacks = 0;
        var index = -1;
        var before = double.NegativeInfinity;
        foreach (var time in sound.Parts[0].NoteTimes)
        {
            if (time <= before + 1e-6) continue;
            before = time;
            attacks++;
            if (time <= now) index++;
        }
        // Attacks past the marks (an interval's two notes played together at the end) light none.
        var marks = Marks;
        if (attacks < marks) return -1;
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

/// <summary>
/// The hands at one moment of a chart, as the highway draws them (the ghost hands, forced on whatever the profile
/// says): what a posture or a grip looks like, beside the words that describe it. <see cref="At"/>: chart seconds.
/// </summary>
public sealed record HandsFigure(Song Song, LessonView View, double At) : Figure((Song?)null);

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
