using RiffRind.Music;
using RiffRind.Songs.Sync;

namespace RiffRind.Songs.Keyboard;

/// <summary>Which hand a keyboard note is written for, where the source says.</summary>
public enum KeyHand { None, Left, Right }

/// <summary>A hand's fingers on a keyboard, numbered as in piano music: the thumb is 1 in either hand.</summary>
public static class KeyFinger
{
    public const int None = 0, Thumb = 1, Index = 2, Middle = 3, Ring = 4, Little = 5;
    public const int Count = 5;
}

/// <summary>The sustain pedal held down from <see cref="Down"/> to <see cref="Up"/> (seconds): notes struck or held
/// meanwhile sound on after their keys are let go.</summary>
public readonly record struct PedalSpan(double Down, double Up)
{
    /// <summary>
    /// The spans the pedal is down for, from the moments it goes down and comes up as a file writes them
    /// (<paramref name="marks"/>, in any order): a pedal still down at <paramref name="end"/> comes up there.
    /// </summary>
    public static List<PedalSpan> FromMarks(IEnumerable<(double Time, bool Down)> marks, double end)
    {
        var spans = new List<PedalSpan>();
        double? down = null;
        foreach (var (time, isDown) in marks.OrderBy(m => m.Time))
        {
            if (isDown)
            {
                down ??= time;
            }
            else if (down is { } from)
            {
                if (time > from) spans.Add(new PedalSpan(from, time));
                down = null;
            }
        }
        if (down is { } held && end > held) spans.Add(new PedalSpan(held, end));
        return spans;
    }
}

/// <summary>A note of a keyboard part: a key held from <see cref="Time"/> for <see cref="Length"/> seconds.</summary>
/// <param name="Pitch">The key (MIDI).</param>
/// <param name="Velocity">How hard it is struck, 1–127.</param>
/// <param name="Finger">The finger the source writes for it, as pianists count them: 1 the thumb to 5 the little
/// finger of its hand (<see cref="KeyFinger"/>); 0: none written.</param>
public readonly record struct KeyboardNote(double Time, double Length, int Pitch, int Velocity = KeyboardNote.Usual, KeyHand Hand = KeyHand.None, int Finger = KeyFinger.None)
{
    /// <summary>The velocity of a note whose source gives none (mezzo-forte).</summary>
    public const int Usual = 80;

    public double End => Time + Length;
}

/// <summary>A part for a keyboard: keys held over time, for one or both hands.</summary>
public sealed class KeyboardPart : Part
{
    public KeyboardPart() => (Instrument, Role) = (Instrument.Keyboard, PartRole.Keys);

    /// <summary>Every note; <see cref="Sorted"/> gives the play order.</summary>
    public List<KeyboardNote> Notes { get; set; } = [];
    /// <summary>Names the source gives to notes struck together at a time ("" for none).</summary>
    public List<(double Time, string Name)> ChordNames { get; set; } = [];
    /// <summary>When the sustain pedal is down, in order; empty where the source has no pedal. Read by the fingering
    /// (a hand may leave a key that is pedalled on); not heard yet (docs/keyboard.md).</summary>
    public List<PedalSpan> Pedal { get; set; } = [];

    public override int NoteCount => Notes.Count;
    public override IEnumerable<double> NoteTimes => Notes.Select(n => n.Time).Order();
    public override double? Start => Notes.Count > 0 ? Notes.Min(n => n.Time) : null;
    public override double End => Notes.Count > 0 ? Notes.Max(n => n.End) : 0;

    /// <summary>The lowest and highest key played; null without notes.</summary>
    public (int Lowest, int Highest)? Range => Notes.Count > 0 ? (Notes.Min(n => n.Pitch), Notes.Max(n => n.Pitch)) : null;

    /// <summary>The notes in play order: by time, notes struck together from the lowest key up. What a chart prepared
    /// from the part indexes (and <see cref="PitchNotes"/> follows).</summary>
    public KeyboardNote[] Sorted() => [.. Notes.OrderBy(n => n.Time).ThenBy(n => n.Pitch)];

    public override PartNote[] PitchNotes()
    {
        var notes = Sorted();
        var heard = new PartNote[notes.Length];
        for (var i = 0; i < notes.Length; i++)
        {
            var n = notes[i];
            var together = i > 0 && StruckTogether(notes[i - 1].Time, n.Time) || i + 1 < notes.Length && StruckTogether(n.Time, notes[i + 1].Time);
            heard[i] = new PartNote(n.Time, n.Length) { Pitch = n.Pitch, Attack = n.Pitch, Traits = together ? NoteTraits.InChord : NoteTraits.None };
        }
        return heard;
    }

    public override PartChord[] PitchChords()
    {
        var notes = Sorted();
        return [.. ChordNames.OrderBy(c => c.Time).Select(c => new PartChord(c.Time, [.. notes.Where(n => StruckTogether(c.Time, n.Time)).Select(n => n.Pitch)], c.Name, Muted: false))];
    }

    public override Part Retimed(Retiming to) => RetimedInto(new KeyboardPart
    {
        Notes = [.. Notes.Select(n => n with { Time = to.Time(n.Time), Length = to.Time(n.End) - to.Time(n.Time) })],
        ChordNames = [.. ChordNames.Select(c => (to.Time(c.Time), c.Name))],
        Pedal = [.. Pedal.Select(p => new PedalSpan(to.Time(p.Down), to.Time(p.Up)))],
    }, to);
}
