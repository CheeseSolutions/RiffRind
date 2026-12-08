using System.Runtime.CompilerServices;
using Fretbuzz.Music;
using Fretbuzz.Music.Notation;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Keyboard;

namespace Fretbuzz.Charts.Keyboard;

/// <summary>
/// A note as a staff writes it: which of the chart's <see cref="Chart.Sounds"/> it is, its place on the staff
/// (<see cref="Staff"/>) and the accidental written before it (its alteration, 0 a natural sign; null: none).
/// </summary>
public readonly record struct StaffNote(int Sound, int Place, int? Accidental);

/// <summary>One staff of a grand staff: its clef, its notes in time order and their rhythm.</summary>
public sealed class KeyStaff
{
    public Clef Clef { get; }
    /// <summary>The staff's notes in time order (a chord's from low to high).</summary>
    public StaffNote[] Notes { get; }
    /// <summary>The notes struck together and the rests, with written values; an onset's notes are in <see cref="Notes"/>.</summary>
    public Onset[] Onsets { get; }

    internal KeyStaff(Clef clef, StaffNote[] notes, Onset[] onsets) => (Clef, Notes, Onsets) = (clef, notes, onsets);

    public int FirstOnset(double time) => Chart.LowerBound(Onsets, time, static o => o.Time);
}

/// <summary>A bar of the grand staff: where it starts, its number and its key signature (<see cref="Harmony.Signature"/>).</summary>
/// <param name="NewKey">Its key signature differs from the bar before it's (the first bar's always does).</param>
public readonly record struct StaffBar(double Time, int Measure, int Signature, bool NewKey);

/// <summary>
/// A chart written on a grand staff, for whoever reads it as sheet music: the right hand's notes on the treble staff,
/// the left hand's on the bass staff (<see cref="KeyHands"/>: the source's hands where it has them), each spelled in
/// the key of its bar (<see cref="ChartTheory.KeyAt"/>) with the accidentals the bar needs, and each staff's rhythm
/// read off the beat grid by the one rule every chart's rhythm follows (<see cref="Chart.Onsets"/>). Built once per
/// chart, when it is first asked for.
/// </summary>
public sealed class KeyStaves
{
    /// <summary>A note no hand is planned for (no key plays it) goes on the treble staff from middle C up.</summary>
    public const int MiddleC = 60;

    public KeyStaff Treble { get; }
    public KeyStaff Bass { get; }
    /// <summary>The bars, from the chart's downbeats; empty when the song has no beat grid.</summary>
    public StaffBar[] Bars { get; }
    /// <summary>When each of the part's chord names is (<see cref="ChartTheory.ChordNames"/> has the names).</summary>
    public double[] ChordTimes { get; }

    private KeyStaves(Chart chart)
    {
        var sounds = chart.Sounds;
        var hands = KeyHands.Of(chart).Fingering.Hands;
        Bars = BarsOf(chart);
        var treble = new List<int>();
        var bass = new List<int>();
        for (var i = 0; i < sounds.Length; i++)
        {
            // (A tied note is its first note held on: written once. Ties across bar lines are not drawn yet.)
            if (sounds[i].Pitch is null || sounds[i].TiedFrom >= 0) continue;
            var right = hands[i] switch { KeyHand.Right => true, KeyHand.Left => false, _ => sounds[i].Pitch >= MiddleC };
            (right ? treble : bass).Add(i);
        }
        Treble = Write(chart, Clef.Treble, treble, Bars);
        Bass = Write(chart, Clef.Bass, bass, Bars);
        ChordTimes = [.. chart.Part.PitchChords().Select(c => c.Time)];
    }

    private static readonly ConditionalWeakTable<Chart, KeyStaves> Made = [];

    public static KeyStaves Of(Chart chart) => Made.GetValue(chart, static c => new KeyStaves(c));

    /// <summary>The bar <paramref name="time"/> is in (the first bar before the first downbeat), or -1 when there are none.</summary>
    public int BarAt(double time)
    {
        if (Bars.Length == 0) return -1;
        return Math.Max(0, Chart.LowerBound(Bars, time + 1e-6, static b => b.Time) - 1);
    }

    /// <summary>The key signature at <paramref name="time"/>: its bar's (none without a beat grid).</summary>
    public int SignatureAt(double time) => BarAt(time) is var b and >= 0 ? Bars[b].Signature : 0;

    private static StaffBar[] BarsOf(Chart chart)
    {
        var bars = new List<StaffBar>();
        var last = int.MinValue;
        foreach (var beat in chart.Beats)
        {
            if (!beat.IsDownbeat) continue;
            var signature = chart.Theory.KeyAt(beat.Time) is { } key ? Harmony.Signature(key) : 0;
            bars.Add(new StaffBar(beat.Time, beat.Measure, signature, signature != last));
            last = signature;
        }
        return [.. bars];
    }

    private static KeyStaff Write(Chart chart, Clef clef, List<int> indices, StaffBar[] bars)
    {
        var sounds = chart.Sounds;
        var notes = new StaffNote[indices.Count];
        var heard = new PartNote[indices.Count];
        var accidentals = new BarAccidentals();
        var bar = -2;
        for (var n = 0; n < indices.Count; n++)
        {
            var sound = sounds[indices[n]];
            heard[n] = sound;
            // The bar's key spells the note; a new bar forgets the accidentals written before it.
            var b = bars.Length == 0 ? -1 : Math.Max(0, Chart.LowerBound(bars, sound.Time + Part.Together, static x => x.Time) - 1);
            var key = b >= 0 && chart.Theory.KeyAt(bars[b].Time) is { } k ? k : chart.Theory.Key ?? new MusicalKey(0, false);
            if (b != bar)
            {
                accidentals.Start(b >= 0 ? bars[b].Signature : Harmony.Signature(key));
                bar = b;
            }
            var pitch = sound.Pitch!.Value;
            var spelling = Harmony.SpellingOf(key, pitch);
            var step = Staff.Step(pitch, spelling);
            notes[n] = new StaffNote(indices[n], Staff.Place(step, clef), accidentals.Write(step, spelling));
        }
        return new KeyStaff(clef, notes, Rhythm.Build(heard, chart.Beats, chart.TimeSignatures));
    }
}
