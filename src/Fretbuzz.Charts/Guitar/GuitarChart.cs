using Fretbuzz.Music;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Charts.Guitar.Hands;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts.Guitar;

/// <summary>
/// A guitar or bass part prepared for playing it: besides what every <see cref="Chart"/> has, its notes on strings
/// and frets, chord frames, where the hand is, the fingering and how both hands move. The guitar's views draw from it.
/// </summary>
public sealed class GuitarChart : Chart
{
    /// <summary>The part, as the guitar part it is.</summary>
    public new GuitarPart Part { get; }
    /// <summary>The notes in play order; <see cref="Chart.Sounds"/> has the same indices.</summary>
    public GuitarNote[] Notes { get; }
    public Chord[] Chords { get; }
    /// <summary>The chart's own hand positions (Rocksmith anchors); empty when the format has none.</summary>
    public HandPosition[] HandPositions { get; }
    /// <summary>What <see cref="HandAt"/> answers from: the chart's hand positions, or the planned fingering's where
    /// the chart has none (Guitar Pro, MusicXML), a finger per fret wide.</summary>
    private readonly HandPosition[] _hands;
    public int Strings { get; }
    /// <summary>Highest fret the chart uses, slides included (0 without notes).</summary>
    public int MaxFret { get; }
    /// <summary>Per chord: lowest and highest fretted fret, lowest and highest string (fret −1 if all open).</summary>
    public (int MinFret, int MaxFret, int MinString, int MaxString)[] ChordFrames { get; }
    /// <summary>Per chord: whether it repeats the previous chord's shape within 2.5 s (its name needn't be said again).</summary>
    public bool[] ChordRepeats { get; }
    /// <summary>Per note: the next note on the same string, or -1 (slides, hammer-ons and pull-offs connect to it).</summary>
    public int[] NextOnString { get; }
    /// <summary>The part's theory with what the neck adds: scale positions, arpeggios.</summary>
    public new GuitarTheory Theory => (GuitarTheory)base.Theory;
    /// <summary>A finger per note and the fretting hand's positions (<see cref="FingeringPlanner"/>).</summary>
    public Fingering Fingering { get; }
    /// <summary>How the fretting hand moves through the chart.</summary>
    public HandMotion Hands { get; }
    /// <summary>How the picking hand plays the chart.</summary>
    public Plucking Plucking { get; }

    /// <summary>The size of the hand the fingering is planned for, on the part's instrument (<see cref="HandReach"/>;
    /// null: a medium hand).</summary>
    public HandSize? Hand { get; }
    /// <summary>Nut to bridge, in millimetres, of the neck the fingering is planned for: the player's own, or the
    /// usual one of the part's instrument (<see cref="HandReach.UsualScale"/>).</summary>
    public double ScaleLength { get; }
    /// <summary>What the strings ask of the hands, in newtons: the player's string set (or the instrument's usual
    /// one) in the part's tuning on that neck.</summary>
    public StringForces Forces { get; }
    /// <summary>The school the fingering follows (<see cref="FingeringStyle"/>; null: rock).</summary>
    public FingeringStyle? Style { get; }

    /// <param name="hand">See <see cref="Hand"/>.</param>
    /// <param name="style">See <see cref="Style"/>.</param>
    /// <param name="scaleLength">The player's neck (<see cref="ScaleLength"/>); null: the instrument's usual.</param>
    /// <param name="strings">The player's string set (<see cref="StringSet.Id"/>); null: the instrument's usual.</param>
    /// <param name="plucking">A pick or the fingers, where the chart doesn't mark plucking fingers (<see cref="Hands.Plucking"/>).</param>
    public GuitarChart(Song song, GuitarPart track, HandSize? hand = null, FingeringStyle? style = null, PluckChoice plucking = PluckChoice.Pick, double? scaleLength = null, string? strings = null) : base(song, track, new GuitarTheory(song, track))
    {
        Part = track;
        Hand = hand;
        Style = style;
        ScaleLength = scaleLength ?? HandReach.UsualScale(track.Instrument);
        PlayedBy = new PlayedBy(hand, style, plucking, scaleLength, strings);
        Notes = track.Sorted();
        Chords = [.. track.Chords];
        HandPositions = [.. track.HandPositions.OrderBy(h => h.Time)];
        Strings = Math.Max(1, track.StringCount);
        MaxFret = Notes.Length == 0 ? 0 : Notes.Max(n => Math.Max(n.Fret, Math.Max(n.SlideTo, n.UnpitchedSlideTo)));
        NextOnString = NextOnStringOf(Notes);
        Forces = new StringForces(StringSet.Find(strings, track.Instrument, Strings), OpenPitches(track, Strings), ScaleLength);
        ChordFrames = new (int, int, int, int)[Chords.Length];
        ChordRepeats = new bool[Chords.Length];
        for (var c = 0; c < Chords.Length; c++)
        {
            var shape = Chords[c].Shape >= 0 && Chords[c].Shape < track.Shapes.Count ? track.Shapes[Chords[c].Shape] : null;
            int minF = int.MaxValue, maxF = -1, minS = int.MaxValue, maxS = -1;
            if (shape is not null)
                for (var s = 0; s < shape.Frets.Length; s++)
                {
                    var f = shape.Frets[s];
                    if (f < 0) continue;
                    minS = Math.Min(minS, s);
                    maxS = Math.Max(maxS, s);
                    if (f == 0) continue;
                    minF = Math.Min(minF, f);
                    maxF = Math.Max(maxF, f);
                }
            ChordFrames[c] = (maxF < 0 ? -1 : minF, maxF, minS == int.MaxValue ? 0 : minS, Math.Max(0, maxS));
            ChordRepeats[c] = c > 0 && Chords[c - 1].Shape == Chords[c].Shape && Chords[c].Time - Chords[c - 1].Time < 2.5;
        }

        // (Under a capo the strings are open at its fret: those notes take no finger, as the theory has them.)
        var fretted = track.Capo > 0 ? [.. Notes.Select(n => n.Fret <= track.Capo ? n with { Fret = 0 } : n)] : Notes;
        Fingering = FingeringPlanner.Plan(fretted, Strings, HandPositions, NextOnString, Forces, track.Shapes, track.ShapeSpans, arpeggios: Theory.Arpeggios,
            reach: HandReach.Of(ScaleLength, hand), style: style);
        _hands = HandPositions.Length > 0 ? HandPositions : [.. Fingering.PositionArray.Select(p => new HandPosition(p.Time, p.Fret, 4))];
        // (The classical school plucks the classical way on any guitar; else the instrument decides.)
        Plucking = new Plucking(Notes, Chords, Beats, NextOnString, Strings, track.Instrument, track.Kind, plucking,
            ReferenceEquals(Fingering.Style, FingeringStyle.Classical) ? PluckStyle.Classical : null, Forces);
        Hands = new HandMotion(Notes, Fingering, Plucking);
    }

    // (A part without a tuning of its string count, as tests make them, is in the standard one.)
    private static int[] OpenPitches(GuitarPart track, int strings) =>
        track.Tuning.Length == strings ? track.Tuning : TuningPresets.StandardPitches(track.Instrument, strings);

    public int FirstChord(double time) => LowerBound(Chords, time - LongestSustain - 0.25, static c => c.Time);

    /// <summary>The hand position in effect at <paramref name="time"/> (the chart's, or the planned fingering's where
    /// the chart has none), or null when nothing is fretted.</summary>
    public HandPosition? HandAt(double time)
    {
        var i = LowerBound(_hands, time + 1e-6, static h => h.Time) - 1;
        return i >= 0 ? _hands[i] : _hands.Length > 0 ? _hands[0] : null;
    }

    /// <summary>The end of the notes struck with note <paramref name="first"/> (<paramref name="notes"/> in time order):
    /// the index after the last that is within <see cref="Together"/> of it.</summary>
    public static int StruckWith(GuitarNote[] notes, int first)
    {
        var end = first + 1;
        while (end < notes.Length && Songs.Part.StruckTogether(notes[first].Time, notes[end].Time)) end++;
        return end;
    }

    /// <summary>Per note: the next note on the same string, or -1.</summary>
    internal static int[] NextOnStringOf(GuitarNote[] notes)
    {
        var next = new int[notes.Length];
        var last = new Dictionary<int, int>();
        for (var i = notes.Length - 1; i >= 0; i--)
        {
            next[i] = last.TryGetValue(notes[i].String, out var n) ? n : -1;
            last[notes[i].String] = i;
        }
        return next;
    }
}
