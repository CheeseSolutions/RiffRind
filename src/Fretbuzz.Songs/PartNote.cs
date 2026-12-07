namespace Fretbuzz.Songs;

/// <summary>What a note is like beyond its pitch, as far as anything that only hears it cares.</summary>
[Flags]
public enum NoteTraits
{
    None = 0,
    /// <summary>Not scored and not part of the harmony (a chart's "ignore", a note the instrument can't play).</summary>
    Ignored = 1 << 0,
    /// <summary>An attack with no pitch at all (a dead note).</summary>
    Dead = 1 << 1,
    /// <summary>Sounds a pitch, but not one to judge it by (a pinch harmonic squeals somewhere above).</summary>
    Indefinite = 1 << 2,
    /// <summary>Sounds an overtone of the written pitch (a natural harmonic): <see cref="PartNote.Attack"/> says which.</summary>
    Overtone = 1 << 3,
    /// <summary>Sounded lightly, without a full attack (a hammer-on, a pull-off, a ghost note).</summary>
    Soft = 1 << 4,
    /// <summary>Struck as one of a chord's notes (not picked alone through an arpeggio).</summary>
    InChord = 1 << 5,
    /// <summary>Trails off without a pitch to hold (an unpitched slide out).</summary>
    TrailsOff = 1 << 6,
}

/// <summary>
/// One note of a part as anything can hear it: when, how long and at what pitch, whatever instrument plays it. A part
/// hands these out in its play order (<see cref="Part.PitchNotes"/>), one per note of its own, so that an index means
/// the same note in both.
/// </summary>
/// <param name="Time">The attack, seconds.</param>
/// <param name="Length">How long it is held, seconds (0: just struck).</param>
public readonly record struct PartNote(double Time, double Length)
{
    /// <summary>The written pitch (MIDI), without bends; null when the note has none on this instrument.</summary>
    public int? Pitch { get; init; }
    /// <summary>
    /// The pitch that sounds when it is struck (MIDI): an overtone at its node, a pre-bent note bent. Null when there
    /// is none to speak of (<see cref="NoteTraits.Dead"/>, <see cref="NoteTraits.Indefinite"/>, an unknown overtone).
    /// </summary>
    public int? Attack { get; init; }
    public NoteTraits Traits { get; init; }
    /// <summary>The note (an index into the same list) this one continues without a new attack; −1: it has its own.</summary>
    public int TiedFrom { get; init; } = -1;
    /// <summary>The pitch a glide ends on (a pitched slide); null: none.</summary>
    public int? GlideTo { get; init; }
    /// <summary>The pitch curve over the note, semitones above <see cref="Pitch"/>; null: none.</summary>
    public BendPoint[]? Bend { get; init; }
    /// <summary>The curve's top, semitones (0: no bend).</summary>
    public double MaxBend { get; init; }
    /// <summary>How far it is bent when struck, semitones (0: not).</summary>
    public double PreBend { get; init; }
    /// <summary>
    /// The tremolo bar over the note (a guitar's <see cref="Guitar.GuitarBar"/>), semitones from the written pitch,
    /// negative down: from the attack to the end, null when the bar rests throughout. Apart from <see cref="Bend"/>:
    /// a bend is the string pushed, the bar moves every string.
    /// </summary>
    public BendPoint[]? Bar { get; init; }

    public bool Is(NoteTraits trait) => (Traits & trait) != 0;
    public double End => Time + Length;
    /// <summary>Belongs to the harmony at its written pitch: not dead, squealing, an overtone or ignored.</summary>
    public bool Plain => (Traits & (NoteTraits.Dead | NoteTraits.Indefinite | NoteTraits.Overtone | NoteTraits.Ignored)) == 0 && Pitch is not null;
    /// <summary>The pitch it holds after the attack, without bends: an overtone's sounding pitch, else the written one.</summary>
    public int? Held => Is(NoteTraits.Overtone) ? Attack : Pitch;
}

/// <summary>
/// Notes struck together that the chart calls a chord, as anything can hear it: its pitches (MIDI, low to high as the
/// instrument orders them; empty when the chart's shape is missing) and the name the chart gives it ("" for none).
/// <see cref="Muted"/>: strummed dead, so there is no harmony to name.
/// </summary>
public sealed record PartChord(double Time, int[] Pitches, string Name, bool Muted);
