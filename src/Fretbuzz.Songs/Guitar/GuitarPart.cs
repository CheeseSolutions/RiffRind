using Fretbuzz.Songs.Sync;

namespace Fretbuzz.Songs.Guitar;

/// <summary>A part for a guitar or a bass: notes on strings and frets, chords as shapes, where the fretting hand sits.</summary>
public sealed class GuitarPart : Part
{
    /// <summary>Open string pitches (MIDI note numbers), lowest string first. The string count comes from here.</summary>
    public int[] Tuning { get; set; } = [];
    /// <summary>Capo fret (0: none). Fret numbers in notes are absolute (a capo at 2 makes open strings fret 2).</summary>
    public int Capo { get; set; }

    /// <summary>Every note at full difficulty, single notes and chord notes alike, sorted by time then string.</summary>
    public List<GuitarNote> Notes { get; set; } = [];
    /// <summary>Chords: notes played together that belong to a chord shape (their notes are in <see cref="Notes"/> too).</summary>
    public List<Chord> Chords { get; set; } = [];
    public List<ChordShape> Shapes { get; set; } = [];
    /// <summary>Where the fretting hand sits (Rocksmith anchors); empty when the source has none.</summary>
    public List<HandPosition> HandPositions { get; set; } = [];
    /// <summary>Held chord shapes and arpeggios over time (Rocksmith handshapes).</summary>
    public List<ShapeSpan> ShapeSpans { get; set; } = [];
    /// <summary>Notes per difficulty level (Rocksmith); empty when the source has only the full chart.</summary>
    public List<List<GuitarNote>> Levels { get; set; } = [];

    public int StringCount => Tuning.Length;
    public override int NoteCount => Notes.Count;
    public override IEnumerable<double> NoteTimes => Notes.Select(n => n.Time);
    public override double? Start => Notes.Count > 0 ? Notes.Min(n => n.Time) : null;
    public override double End => Notes.Count > 0 ? Notes.Max(n => n.Time + n.Sustain) : 0;

    public override Part Retimed(Retiming to)
    {
        GuitarNote Note(GuitarNote n) => n with
        {
            Time = to.Time(n.Time),
            Sustain = to.Span(n.Time, n.Sustain),
            Bend = n.Bend is null ? null : [.. n.Bend.Select(b => b with { Time = to.Time(b.Time) })],
        };
        return RetimedInto(new GuitarPart
        {
            Tuning = Tuning, Capo = Capo, Shapes = Shapes,
            Notes = [.. Notes.Select(Note)],
            Chords = [.. Chords.Select(c => c with { Time = to.Time(c.Time), Sustain = to.Span(c.Time, c.Sustain) })],
            HandPositions = [.. HandPositions.Select(h => h with { Time = to.Time(h.Time) })],
            ShapeSpans = [.. ShapeSpans.Select(s => s with { Start = to.Time(s.Start), End = to.Time(s.End) })],
            Levels = [.. Levels.Select(level => level.Select(Note).ToList())],
        }, to);
    }

    /// <summary>The note's pitch as a MIDI note number (ignoring <see cref="CentOffset"/>).</summary>
    public int Pitch(in GuitarNote note) => Tuning[note.String] + note.Fret;

    /// <summary>A natural harmonic's pitch above the open string by fret (nodes at 1/2, 1/3, 1/4, 1/5 of the string); −1 if none.</summary>
    public static int HarmonicInterval(int fret) => fret switch
    {
        12 => 12,
        7 or 19 => 19,
        5 or 24 => 24,
        4 or 9 or 16 => 28,
        3 => 31,
        _ => -1,
    };

    /// <summary>
    /// The pitch a note sounds at its attack (MIDI): natural harmonics at their node, pre-bends bent. Null when it has
    /// none to speak of (dead notes, pinch harmonics, unknown harmonic nodes).
    /// </summary>
    public int? AttackPitch(in GuitarNote n)
    {
        if (n.String >= Tuning.Length || n.Has(Technique.Mute) || n.Has(Technique.PinchHarmonic)) return null;
        if (n.Has(Technique.Harmonic))
        {
            var interval = HarmonicInterval(n.Fret);
            return interval < 0 ? null : Tuning[n.String] + interval;
        }
        var pitch = Pitch(n);
        // A pre-bend sounds bent from the attack.
        if (n.PreBent) pitch += (int)Math.Round(n.PreBend);
        return pitch;
    }
}
