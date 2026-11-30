using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Learn.Lessons;

/// <summary>What many lessons use: interval names, chords by name, figures of chords, quiz helpers.</summary>
internal static class Common
{
    /// <summary>The views of a drill: fret numbers, no key or chord labels (they'd name a drill as if it were music).</summary>
    public static readonly LessonView Drill = new() { Theory = false, FretNumbers = true };
    /// <summary>A drill with the ghost hands.</summary>
    public static readonly LessonView Hands = new() { Theory = false, FretNumbers = true, GhostHands = true };
    /// <summary>Chord exercises: chord names on, ghost hands and finger numbers.</summary>
    public static readonly LessonView Chords = new() { Theory = true, FretNumbers = true, GhostHands = true, FingerNumbers = true };

    private static readonly (string Short, string Name)[] IntervalNames =
    [
        ("P1", "unison"), ("m2", "minor second"), ("M2", "major second"), ("m3", "minor third"), ("M3", "major third"),
        ("P4", "perfect fourth"), ("TT", "tritone"), ("P5", "perfect fifth"), ("m6", "minor sixth"), ("M6", "major sixth"),
        ("m7", "minor seventh"), ("M7", "major seventh"), ("P8", "octave"),
    ];

    /// <summary>Short name of an interval of <paramref name="semitones"/> (0–12): "m3".</summary>
    public static string IntervalShort(int semitones) => IntervalNames[semitones].Short;

    /// <summary>The name of an interval of <paramref name="semitones"/> (0–12), as a shared text ("minor third").</summary>
    public static Text Interval(LessonBuilder b, int semitones)
    {
        // Every name is registered whichever is asked, so the string table has them all.
        var result = default(Text);
        for (var i = 0; i < IntervalNames.Length; i++)
        {
            var text = b.Shared("interval." + IntervalNames[i].Short, IntervalNames[i].Name);
            if (i == semitones) result = text;
        }
        return result;
    }

    /// <summary>The English name of an interval, for putting into a text's placeholder (the lesson's own words are English; §9 D8).</summary>
    public static string IntervalWords(int semitones) => IntervalNames[semitones].Name;

    public static ChordSymbol Chord(string name) => ChordSymbol.Parse(name) ?? throw new ArgumentException(name);

    /// <summary>Sounds are made on a guitar: on a bass, chords would be roots only, so chord sounds use a standard guitar.</summary>
    public static LessonContext SoundContext(LessonContext c) => c.IsBass ? LessonContext.Standard : c;

    /// <summary>Chord boxes for <paramref name="names"/> on this instrument (the easiest fingering each), with their sound.</summary>
    /// On a bass the boxes are a standard guitar's (the lessons say so).
    public static ChordFigure Boxes(LessonBuilder b, params string[] names)
    {
        var c = SoundContext(b.Context);
        var list = new List<(string, ChordFingering)>();
        var chords = new List<ChordSymbol>();
        foreach (var name in names)
        {
            var chord = Chord(name);
            if (Shape(c, chord) is { } shape)
            {
                list.Add((name, shape));
                chords.Add(chord);
            }
        }
        return new ChordFigure(list, chords.Count > 0 ? b.Sound(chords, 70, 3) : null);
    }

    /// <summary>
    /// How a lesson fingers <paramref name="chord"/>: the easiest way, or with <paramref name="barre"/> a closed shape
    /// (no open strings) as low on the neck as there is one.
    /// </summary>
    public static ChordFingering? Shape(LessonContext c, ChordSymbol chord, bool barre = false)
    {
        if (c.IsBass) return null;
        if (!barre) return c.Fingering(chord);
        var all = ChordFingerings.For(chord, c.AsTuning, 8);
        return all.Where(f => f.Position > 0 && !f.Frets.Contains(0)).OrderBy(f => f.Position).FirstOrDefault() ?? (all.Count > 0 ? all[0] : null);
    }

    /// <summary>Strums chord <paramref name="name"/> with <paramref name="pattern"/> (beats from the bar's start, down on whole beats, up between) for <paramref name="bars"/> bars from <paramref name="bar"/>.</summary>
    public static void Strum(ChartBuilder chart, int bar, int bars, ChordSymbol chord, ReadOnlySpan<double> pattern, int beatsPerBar = 4, bool barre = false)
    {
        var c = chart.Context;
        for (var k = 0; k < bars; k++)
            for (var i = 0; i < pattern.Length; i++)
            {
                var beat = (bar + k) * beatsPerBar + pattern[i];
                var next = i + 1 < pattern.Length ? pattern[i + 1] : beatsPerBar;
                var stroke = Math.Abs(pattern[i] - Math.Round(pattern[i])) < 1e-6 ? Stroke.Down : Stroke.Up;
                if (barre && Shape(c, chord, true) is { } shape) chart.Chord(beat, chord.Name(), shape.Frets, shape.Fingers, next - pattern[i], stroke);
                else chart.Chord(beat, chord, next - pattern[i], stroke);
            }
    }

    /// <summary>The figure of a rhythm: the pattern's notes (beats from the bar's start) over <paramref name="bars"/> bars, with strokes when <paramref name="strokes"/>.</summary>
    public static RhythmFigure Rhythm(ReadOnlySpan<double> pattern, int beatsPerBar = 4, int bars = 1, int subdivision = 2, bool strokes = false, Song? sound = null)
    {
        var notes = new List<RhythmNote>();
        for (var k = 0; k < bars; k++)
            for (var i = 0; i < pattern.Length; i++)
            {
                var next = i + 1 < pattern.Length ? pattern[i + 1] : beatsPerBar;
                var whole = Math.Abs(pattern[i] - Math.Round(pattern[i])) < 1e-6;
                notes.Add(new RhythmNote(k * beatsPerBar + pattern[i], next - pattern[i], Stroke: strokes ? (whole ? Stroke.Down : Stroke.Up) : Stroke.Unknown));
            }
        return new RhythmFigure(beatsPerBar, bars, notes, subdivision, sound);
    }

    /// <summary>Chords strummed in <paramref name="pattern"/>, a bar each, for a figure's sound (on a standard guitar on a bass).</summary>
    public static Song StrumSound(LessonBuilder b, ReadOnlySpan<double> pattern, double bpm, params string[] chords)
    {
        var chart = new ChartBuilder(SoundContext(b.Context), bpm, countInBars: 0);
        for (var i = 0; i < chords.Length; i++) Strum(chart, i, 1, Chord(chords[i]), pattern);
        return chart.Build(b.LessonId, "");
    }

    /// <summary>Each chord picked string by string, low to high, every note ringing on until the next chord: an arpeggio.</summary>
    public static Song ArpeggioSound(LessonBuilder b, double bpm, out double[] starts, params string[] chords)
    {
        var at = new List<double>();
        var c = SoundContext(b.Context);
        var chart = new ChartBuilder(c, bpm, countInBars: 0);
        var beat = 0.0;
        foreach (var name in chords)
        {
            if (Shape(c, Chord(name)) is not { } shape) continue;
            var strings = Enumerable.Range(0, shape.Frets.Length).Where(s => shape.Frets[s] >= 0).ToArray();
            var end = beat + strings.Length * 0.5 + 1;
            at.Add(beat * 60 / bpm);
            foreach (var s in strings)
            {
                chart.Note(beat, s, shape.Frets[s], end - beat, shape.Fingers[s]);
                beat += 0.5;
            }
            beat = end;
        }
        starts = [.. at];
        return chart.Build(b.LessonId, "");
    }

    /// <summary>
    /// A rhythm against the pulse: <paramref name="low"/> beats on the lowest open string (the pulse, or the strong beats),
    /// <paramref name="high"/> on a higher one, so beats and the notes between them can be told apart.
    /// </summary>
    public static Song PulseSound(LessonBuilder b, ReadOnlySpan<double> low, ReadOnlySpan<double> high, int beatsPerBar = 4, int bars = 2, double bpm = 80)
    {
        var chart = new ChartBuilder(b.Context, bpm, beatsPerBar, countInBars: 0);
        var up = Math.Min(2, b.Context.Highest);
        for (var k = 0; k < bars; k++)
        {
            foreach (var p in low) chart.Note(k * beatsPerBar + p, 0, 0, 0.4);
            foreach (var p in high) chart.Note(k * beatsPerBar + p, up, 0, 0.4);
        }
        return chart.Build(b.LessonId, "");
    }

    /// <summary>Mark times (<see cref="Figure.MarkTimes"/>) from beats of a sound at <paramref name="bpm"/>.</summary>
    public static double[] At(double bpm, IEnumerable<double> beats) => [.. beats.Select(x => x * 60 / bpm)];

    /// <summary>The same pattern on an open string, for a rhythm figure's sound.</summary>
    public static Song RhythmSound(LessonBuilder b, ReadOnlySpan<double> pattern, int beatsPerBar = 4, int bars = 1, double bpm = 80)
    {
        var chart = new ChartBuilder(b.Context, bpm, beatsPerBar, countInBars: 0);
        for (var k = 0; k < bars; k++)
            for (var i = 0; i < pattern.Length; i++)
            {
                var next = i + 1 < pattern.Length ? pattern[i + 1] : beatsPerBar;
                chart.Note(k * beatsPerBar + pattern[i], 0, 0, Math.Min(1.5, next - pattern[i]));
            }
        return chart.Build(b.LessonId, "");
    }

    /// <summary>Options in random order with the right one among them: returns them and the right one's index.</summary>
    public static (Text[] Options, int Correct) Shuffle(Random random, Text right, IEnumerable<Text> wrong)
    {
        var all = wrong.Prepend(right).ToArray();
        var order = all.Select(_ => random.Next()).ToArray();
        Array.Sort(order, all);
        return (all, Array.IndexOf(all, right));
    }

    /// <summary>
    /// <paramref name="items"/> in a random order (a pool to take wrong answers from, an order to ask in). The random
    /// numbers are drawn one per item as they are enumerated, so a seeded quiz asks the same.
    /// </summary>
    public static IOrderedEnumerable<T> Shuffled<T>(this IEnumerable<T> items, Random random) => items.OrderBy(_ => random.Next());

    /// <summary>A note picked low on the neck: string 0–1 (the root strings), fret 1–7.</summary>
    public static (int String, int Fret) LowNote(LessonContext c, Random random) => (random.Next(Math.Min(2, c.Strings)), 1 + random.Next(7));

    /// <summary>A neck figure with one root dot named by its note, and the strings around it lit.</summary>
    public static NeckFigure Dot(LessonContext c, int s, int fret, int frets = 12) =>
        new(Math.Max(frets, fret + 2), [new FigureDot(s, fret, c.NoteName(s, fret), DotKind.Root)], Lit: [s]);

    /// <summary>A note where it sounds <paramref name="pitch"/>, on the lowest string from <paramref name="from"/> up that reaches it within 12 frets.</summary>
    public static (int String, int Fret)? Where(LessonContext c, int pitch, int from = 0)
    {
        for (var s = from; s < c.Strings; s++)
        {
            var f = pitch - c.Tuning[s];
            if (f is >= 0 and <= 12) return (s, f);
        }
        return null;
    }
}
