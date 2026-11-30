using Fretbuzz.Music;
using Fretbuzz.Music.Guitar;

namespace Fretbuzz.Learn.Guitar;

/// <summary>
/// A guitar or bass a lesson is built for: its tuning (open pitches, lowest string first) and the player's hand.
/// Every position, name and exercise is worked out from it, not written down.
/// </summary>
public sealed record GuitarContext(Instrument Instrument, int[] Tuning, bool LeftHanded = false) : LessonContext(Instrument)
{
    public static GuitarContext Standard { get; } = new(Instrument.Guitar, TuningPresets.StandardPitches(Instrument.Guitar, 6));

    public int Strings => Tuning.Length;
    /// <summary>The highest-pitched string (the thinnest).</summary>
    public int Highest => Tuning.Length - 1;
    public bool IsBass => Instrument == Instrument.Bass;
    public int Pitch(int s, int fret) => Tuning[s] + fret;
    /// <summary>A string's name: its open note ("E", "A").</summary>
    public string StringName(int s) => Notes.PitchClass(Tuning[s], signs: true);
    /// <summary>A note's name without the octave ("F♯").</summary>
    public string NoteName(int s, int fret, bool flats = false) => Notes.PitchClass(Pitch(s, fret), flats, signs: true);
    public override string InstrumentWord => IsBass ? "bass" : "guitar";
    /// <summary>Sounds are made on a guitar: a bass would sound only the roots of chords, so its lessons' sounds use a standard guitar.</summary>
    public override GuitarContext Sounds => IsBass ? Standard : this;
    /// <summary>A few frets up the second string.</summary>
    public override int Comfortable => Sounds.Tuning[Math.Min(1, Highest)];
    public override GuitarChartBuilder Chart(double bpm, int beatsPerBar = 4, int countInBars = 1) => new(this, bpm, beatsPerBar, countInBars);
    /// <summary>A chart for a sound: no count-in.</summary>
    public new GuitarChartBuilder Phrase(double bpm, int beatsPerBar = 4) => Chart(bpm, beatsPerBar, countInBars: 0);

    /// <summary>The strings' names from low to high ({s0}…), the lowest and highest ({low}, {high}), the instrument
    /// ({instrument}), how many strings ({strings}), all the names ({names}).</summary>
    public override TextArg[] Words()
    {
        var args = new List<TextArg>
        {
            new("low", StringName(0)), new("high", StringName(Highest)),
            new("instrument", InstrumentWord), new("strings", Strings.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("names", string.Join(' ', Enumerable.Range(0, Strings).Select(StringName))),
        };
        for (var s = 0; s < Strings; s++) args.Add(new("s" + s, StringName(s)));
        return [.. args];
    }

    /// <summary>Built twice when the lesson changes chords: once to learn which follow which, once with them fingered for that (<see cref="ChordVocabulary"/>).</summary>
    public override IReadOnlyList<Step> Build(Func<LessonContext, IReadOnlyList<Step>> steps)
    {
        var chords = new ChordVocabulary();
        var first = steps(this with { Chords = chords });
        if (!chords.HasChanges) return first;
        chords.Settle();
        return steps(this with { Chords = chords });
    }

    /// <summary>A guitar plays a guitar's parts and a bass a bass's, with no more strings than it has; chords are a guitar's.</summary>
    public override PartFit? Fit(Index.PartFacts part)
    {
        if (part.Instrument != Instrument || part.Tuning.Length > Strings) return null;
        var tuned = part.Tuning.AsSpan().SequenceEqual(Tuning);
        var close = tuned || (part.Tuning.Length == Tuning.Length && part.Tuning.Zip(Tuning).Count(x => x.First != x.Second) <= 1);
        return new PartFit(tuned, close, Chords: !IsBass);
    }

    /// <summary>A note where it sounds <paramref name="pitch"/>, on the lowest string from <paramref name="from"/> up that reaches it within 12 frets.</summary>
    public (int String, int Fret)? Where(int pitch, int from = 0)
    {
        for (var s = from; s < Strings; s++)
        {
            var f = pitch - Tuning[s];
            if (f is >= 0 and <= 12) return (s, f);
        }
        return null;
    }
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
