using RiffRind.Music.Guitar;
using RiffRind.Songs.Guitar;
using RiffRind.Music;
using RiffRind.Songs;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>The fretting hand's index finger is at <see cref="Fret"/> from <see cref="Time"/> (a finger per fret from there).</summary>
public readonly record struct HandShift(double Time, int Fret)
{
    /// <summary>From when the hand may go there: the last thing it plays where it was before (or a slide's start).</summary>
    public double Free { get; init; } = double.NegativeInfinity;
    /// <summary>By when the hand has to be there: its first note there, or earlier where a finger comes down ahead
    /// of that note (a pre-bend's, <see cref="HandIntent.PreBendDown"/>). The hand is there as early as it can be.</summary>
    public double By { get; init; } = Time;
}

/// <summary>
/// How a chart is fingered (the ghost hands, the tab's finger digits): a finger per note and where the fretting hand
/// is over time. Built once per track by <see cref="FingeringPlanner"/>.
/// </summary>
public sealed class Fingering
{
    /// <summary>A note's finger: the thumb (over the neck), or none (an open string, a note tapped by the picking hand).</summary>
    public const sbyte Thumb = 0, None = -1;

    private readonly sbyte[] _fingers, _liesFrom, _liesTo;
    private readonly bool[] _tapped, _fromChart;
    private readonly double[] _heldUntil, _heldFrom;
    private readonly HandShift[] _positions;

    /// <summary>Per chart note: the fretting finger, 1–4 (index–pinky), <see cref="Thumb"/> or <see cref="None"/>.</summary>
    public ReadOnlySpan<sbyte> Fingers => _fingers;
    /// <summary>Per chart note: played on the neck by the picking hand (tapped).</summary>
    public ReadOnlySpan<bool> Tapped => _tapped;
    /// <summary>Per chart note: the finger is the chart's own, not worked out.</summary>
    public ReadOnlySpan<bool> FromChart => _fromChart;
    /// <summary>Where the fretting hand is, in time order (at least one entry when the chart has a fretted note).</summary>
    public ReadOnlySpan<HandShift> Positions => _positions;
    internal HandShift[] PositionArray => _positions;
    /// <summary>Per chart note: until when its finger holds it at least (a note left ringing under the notes after it).</summary>
    public ReadOnlySpan<double> HeldUntil => _heldUntil;
    /// <summary>Per chart note: from when its finger is down (before the note itself, where the hand takes a whole
    /// shape at once and the picking goes through it string by string).</summary>
    public ReadOnlySpan<double> HeldFrom => _heldFrom;
    /// <summary>Per chart note: the strings its finger lies across at the note, lowest and highest (both the note's
    /// own string unless the finger is a barre of a held shape).</summary>
    public ReadOnlySpan<sbyte> LiesFrom => _liesFrom;
    public ReadOnlySpan<sbyte> LiesTo => _liesTo;
    /// <summary>The hand the plan is made for: how far its fingers reach (what the hand's motion holds them to as
    /// well), and the school it fingers by.</summary>
    public HandReach Reach { get; init; } = HandReach.Guitar;
    public FingeringStyle Style { get; init; } = FingeringStyle.Rock;
    /// <summary>What the hand does with the fingering: holds, guides, grips (<see cref="HandIntent"/>).</summary>
    public HandIntent Intent { get; internal set; } = HandIntent.None;
    /// <summary>What the strings ask of the hand with this fingering, in newtons (<see cref="HandLoad"/>).</summary>
    public HandLoad Load { get; internal set; } = null!;
    /// <summary>Per chart note: which way its string goes when the note is bent or shaken: 1 toward the higher
    /// strings, −1 toward the lower ones, 0 a note that is neither (<see cref="HandIntent.BendDirections"/>).</summary>
    public ReadOnlySpan<sbyte> BendToward => _bendToward;
    private sbyte[] _bendToward = [];
    internal void Bends(sbyte[] toward) => _bendToward = toward;

    internal Fingering(sbyte[] fingers, bool[] tapped, bool[] fromChart, HandShift[] positions, double[] heldUntil, double[] heldFrom, sbyte[] liesFrom, sbyte[] liesTo)
    {
        _heldUntil = heldUntil;
        _heldFrom = heldFrom;
        _liesFrom = liesFrom;
        _liesTo = liesTo;
        _fingers = fingers;
        _tapped = tapped;
        _fromChart = fromChart;
        _positions = positions;
    }

    /// <summary>Until when chart note <paramref name="index"/> (<paramref name="note"/>) is held down: while it sounds,
    /// and as long as the fingering keeps its finger on it.</summary>
    public double HeldEnd(int index, in GuitarNote note) => Math.Max(note.Time + note.Sustain, _heldUntil[index]);

    /// <summary>The index finger's fret at <paramref name="time"/> (the first position before it; 1 without any).</summary>
    public int PositionAt(double time)
    {
        var i = GuitarChart.LowerBound(_positions, time + 1e-6, static p => p.Time) - 1;
        return i >= 0 ? _positions[i].Fret : _positions.Length > 0 ? _positions[0].Fret : 1;
    }
}
