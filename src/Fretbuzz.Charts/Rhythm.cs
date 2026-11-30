using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts;

/// <summary>
/// Notes struck together (or a rest), with the written value read off the beat grid: the time to the next onset,
/// cut at the bar line, quantized to whole … 32nd (optionally dotted).
/// </summary>
/// <param name="FirstNote">Index of the first note in <see cref="ChartData.Notes"/>; -1 for a rest.</param>
/// <param name="Value">Base value as a fraction of a whole note (1, 0.5, 0.25 … 0.03125).</param>
/// <param name="Beat">The beat the onset falls in, which groups beams.</param>
public readonly record struct Onset(double Time, int FirstNote, int Count, double Value, bool Dotted, int Beat)
{
    public bool IsRest => FirstNote < 0;
    /// <summary>Beams (8th: 1, 16th: 2, 32nd: 3), 0 for quarter and longer.</summary>
    public int Beams => Value <= 0.126 ? (int)Math.Round(Math.Log2(0.25 / Value)) : 0;
}

internal static class Rhythm
{
    private static readonly double[] Values = [1, 0.5, 0.25, 0.125, 0.0625, 0.03125];

    /// <summary>The written value closest to <paramref name="whole"/> whole notes (log distance).</summary>
    public static (double Value, bool Dotted) Quantize(double whole)
    {
        double best = 1, bestError = double.MaxValue;
        var dotted = false;
        foreach (var v in Values)
            foreach (var dot in (ReadOnlySpan<bool>)[false, true])
            {
                var length = dot ? v * 1.5 : v;
                if (dot && v >= 1) continue;
                var error = Math.Abs(Math.Log(Math.Max(whole, 1e-6) / length));
                if (error < bestError - 1e-9) { best = v; dotted = dot; bestError = error; }
            }
        return (best, dotted);
    }

    /// <summary>Builds the onsets of a track. <paramref name="notes"/> are sorted by time.</summary>
    public static Onset[] Build(GuitarNote[] notes, Beat[] beats, IReadOnlyList<TimeSignature> signatures)
    {
        if (notes.Length == 0 || beats.Length < 2) return [];
        var groups = new List<(double Time, int First, int Count)>();
        for (var i = 0; i < notes.Length;)
        {
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time < ChartData.Together) j++;
            groups.Add((notes[i].Time, i, j - i));
            i = j;
        }
        var grid = new BeatGrid(beats, signatures);
        var result = new List<Onset>(groups.Count + 16);
        var lastBar = -1;
        for (var g = 0; g < groups.Count; g++)
        {
            var (time, first, count) = groups[g];
            var position = grid.Position(time);
            var bar = grid.BarStart(position);
            // Rests: whole empty bars and the gap from a new bar's line to its first onset.
            if (bar > lastBar)
            {
                if (lastBar >= 0)
                    for (var b = grid.NextBar(lastBar); b >= 0 && b < bar; b = grid.NextBar(b))
                        result.Add(new Onset(beats[b].Time, -1, 0, 1, false, b));
                var gap = (position - bar) / grid.Denominator(time);
                if (gap >= 1 / 32.0 - 1e-3)
                {
                    var (v, d) = Quantize(gap);
                    result.Add(new Onset(beats[bar].Time, -1, 0, v, d, bar));
                }
                lastBar = bar;
            }
            double end;
            if (g + 1 < groups.Count) end = grid.Position(groups[g + 1].Time);
            else
            {
                // The last onset lasts as long as it rings (at least a beat).
                var sustain = 0.0;
                for (var k = first; k < first + count; k++) sustain = Math.Max(sustain, notes[k].Sustain);
                end = Math.Max(position + 1, grid.Position(time + sustain));
            }
            var barEnd = grid.NextBar(bar);
            if (barEnd >= 0) end = Math.Min(end, barEnd);
            var (value, dotted) = Quantize(Math.Max(end - position, 0.01) / grid.Denominator(time));
            result.Add(new Onset(time, first, count, value, dotted, (int)Math.Floor(position + 1e-6)));
        }
        return [.. result];
    }

    /// <summary>For each note, the index of the next note on the same string (-1 if none).</summary>
    public static int[] NextOnString(GuitarNote[] notes)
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

/// <summary>Song time ↔ fractional beat index, and bar lines, from the beat list.</summary>
internal sealed class BeatGrid(Beat[] beats, IReadOnlyList<TimeSignature> signatures)
{
    /// <summary>Fractional index into the beats (extrapolated before the first and after the last).</summary>
    public double Position(double time)
    {
        var i = ChartData.LowerBound(beats, time, static b => b.Time);
        if (i == 0) i = 1;
        if (i >= beats.Length) i = beats.Length - 1;
        var a = beats[i - 1];
        var b = beats[i];
        return i - 1 + (time - a.Time) / Math.Max(1e-6, b.Time - a.Time);
    }

    /// <summary>The index of the bar's first beat that <paramref name="position"/> falls in.</summary>
    public int BarStart(double position)
    {
        var i = Math.Clamp((int)Math.Floor(position + 1e-6), 0, beats.Length - 1);
        while (i > 0 && !beats[i].IsDownbeat) i--;
        return i;
    }

    /// <summary>The next bar's first beat after beat <paramref name="bar"/>, or -1.</summary>
    public int NextBar(int bar)
    {
        for (var i = bar + 1; i < beats.Length; i++) if (beats[i].IsDownbeat) return i;
        return -1;
    }

    /// <summary>Beats per whole note at <paramref name="time"/> (the time signature's lower number; 4 by default).</summary>
    public int Denominator(double time)
    {
        var d = 4;
        foreach (var s in signatures) { if (s.Time <= time + 1e-6) d = s.Denominator; else break; }
        return d > 0 ? d : 4;
    }
}
