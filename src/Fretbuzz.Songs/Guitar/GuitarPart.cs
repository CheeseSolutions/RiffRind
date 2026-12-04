using Fretbuzz.Songs.Sync;

namespace Fretbuzz.Songs.Guitar;

/// <summary>A part for a guitar or a bass: notes on strings and frets, chords as shapes, where the fretting hand sits.</summary>
public sealed class GuitarPart : Part
{
    /// <summary>Open string pitches (MIDI note numbers), lowest string first. The string count comes from here.</summary>
    public int[] Tuning { get; set; } = [];
    /// <summary>Capo fret (0: none). Fret numbers in notes are absolute (a capo at 2 makes open strings fret 2).</summary>
    public int Capo { get; set; }
    /// <summary>What kind of guitar the part is written for, where the source says.</summary>
    public GuitarKind Kind { get; set; }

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

    /// <summary>The notes in play order: by time, notes struck together from the lowest string up. What a chart
    /// prepared from the part indexes (and <see cref="PitchNotes"/> follows).</summary>
    public GuitarNote[] Sorted() => [.. Notes.OrderBy(n => n.Time).ThenBy(n => n.String)];

    /// <summary>
    /// Per note of <paramref name="notes"/> (in play order, <see cref="Sorted"/> or a stretch of it): the note it is
    /// tied from, or −1. A note is tied when the one before it on its string links into it
    /// (<see cref="Technique.LinkNext"/>): it has no attack of its own. The one place that works ties out: what is
    /// heard (<see cref="PartNote.TiedFrom"/>), synthesized, drawn ringing and plucked all read this.
    /// </summary>
    public static int[] TiedFrom(GuitarNote[] notes)
    {
        var tiedFrom = new int[notes.Length];
        var lastOnString = new Dictionary<int, int>();
        for (var i = 0; i < notes.Length; i++)
        {
            tiedFrom[i] = lastOnString.TryGetValue(notes[i].String, out var p) && notes[p].Has(Technique.LinkNext) ? p : -1;
            lastOnString[notes[i].String] = i;
        }
        return tiedFrom;
    }

    public override PartNote[] PitchNotes()
    {
        var notes = Sorted();
        var heard = new PartNote[notes.Length];
        var ties = TiedFrom(notes);
        for (var i = 0; i < notes.Length; i++)
        {
            ref readonly var n = ref notes[i];
            var tiedFrom = ties[i];
            var onNeck = n.String >= 0 && n.String < Tuning.Length;
            var traits = NoteTraits.None;
            if (n.Has(Technique.Ignore) || !onNeck) traits |= NoteTraits.Ignored;
            if (n.Has(Technique.Mute)) traits |= NoteTraits.Dead;
            if (n.Has(Technique.PinchHarmonic)) traits |= NoteTraits.Indefinite;
            if (n.Has(Technique.Harmonic)) traits |= NoteTraits.Overtone;
            if (n.Has(Technique.HammerOn) || n.Has(Technique.PullOff) || n.Has(Technique.Ghost)) traits |= NoteTraits.Soft;
            if (n.Chord >= 0 && !n.Has(Technique.Arpeggio)) traits |= NoteTraits.InChord;
            if (n.UnpitchedSlideTo >= 0) traits |= NoteTraits.TrailsOff;
            heard[i] = new PartNote(n.Time, n.Sustain)
            {
                Pitch = onNeck ? Pitch(n) : null,
                Attack = onNeck ? AttackPitch(n) : null,
                Traits = traits,
                TiedFrom = tiedFrom,
                GlideTo = onNeck && n.SlideTo >= 0 ? Tuning[n.String] + n.SlideTo : null,
                Bend = n.Bend,
                MaxBend = n.MaxBend,
                PreBend = n.PreBend,
            };
        }
        return heard;
    }

    public override PartChord[] PitchChords()
    {
        var chords = new PartChord[Chords.Count];
        for (var c = 0; c < chords.Length; c++)
        {
            var chord = Chords[c];
            var muted = (chord.Style & ChordStyle.Mute) != 0;
            if (chord.Shape < 0 || chord.Shape >= Shapes.Count) { chords[c] = new PartChord(chord.Time, [], "", muted); continue; }
            var shape = Shapes[chord.Shape];
            var pitches = new List<int>(shape.Frets.Length);
            for (var s = 0; s < shape.Frets.Length && s < Tuning.Length; s++)
                if (shape.Frets[s] >= 0) pitches.Add(Tuning[s] + shape.Frets[s]);
            chords[c] = new PartChord(chord.Time, [.. pitches], shape.Name, muted);
        }
        return chords;
    }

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
            Tuning = Tuning, Capo = Capo, Shapes = Shapes, Kind = Kind,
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
