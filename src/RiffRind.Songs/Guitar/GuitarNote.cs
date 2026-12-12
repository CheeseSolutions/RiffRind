namespace RiffRind.Songs.Guitar;

[Flags]
public enum Technique : uint
{
    None = 0,
    HammerOn = 1 << 0,
    PullOff = 1 << 1,
    PalmMute = 1 << 2,
    /// <summary>Fret-hand mute: a dead note.</summary>
    Mute = 1 << 3,
    Harmonic = 1 << 4,
    PinchHarmonic = 1 << 5,
    Tremolo = 1 << 6,
    Vibrato = 1 << 7,
    Accent = 1 << 8,
    Tap = 1 << 9,
    Slap = 1 << 10,
    Pop = 1 << 11,
    /// <summary>Tied into the next note on the same string (no new attack).</summary>
    LinkNext = 1 << 12,
    /// <summary>Not scored (Rocksmith "ignore").</summary>
    Ignore = 1 << 13,
    LetRing = 1 << 14,
    Ghost = 1 << 15,
    Staccato = 1 << 16,
    // (1 << 17 was "part of a chord": GuitarNote.Chord says so.)
    /// <summary>Played as part of an arpeggio shape.</summary>
    Arpeggio = 1 << 18,
    // (1 << 19 was a repeated chord drawn without frets: that is the chord's, ChordStyle.HighDensity.)
    /// <summary>With <see cref="Tap"/>: tapped by the fretting hand (a hammer-on from nowhere), not the picking hand.</summary>
    FretHandTap = 1 << 20,
}

/// <summary>The picking hand's stroke: down is toward the highest string.</summary>
public enum Stroke : byte { Unknown, Down, Up }

/// <summary>The picking hand's finger that plucks a note, where the chart says (classical p, i, m, a, c).</summary>
public enum Pluck : byte { Unknown, Thumb, Index, Middle, Ring, Little }

/// <summary>What a guitar part is written for, where the source says: the way the fingers pluck it when it is
/// played with the fingers (nylon strings the classical way). Not whether it is: that is chosen per part.</summary>
public enum GuitarKind : byte { Unknown, Electric, Steel, Nylon }

/// <summary>One note on one string. <see cref="String"/> 0 is the lowest-pitched string.</summary>
public readonly record struct GuitarNote(double Time, int String, int Fret)
{
    /// <summary>A staccato note: the fretting hand stops it this soon (or halfway to the next note on its string,
    /// if that comes sooner). [EST: by ear.]</summary>
    public const double StaccatoHold = 0.12;

    /// <summary>When a staccato note is stopped, with <paramref name="untilNext"/> seconds to the next note on its
    /// string: what the fretting hand does and the synth plays.</summary>
    public double StaccatoEnd(double untilNext) => Time + Math.Min(StaccatoHold, untilNext / 2);

    public double Sustain { get; init; }
    public Technique Techniques { get; init; }
    /// <summary>Fret a pitched slide ends on (-1: no slide).</summary>
    public int SlideTo { get; init; } = -1;
    /// <summary>Fret an unpitched slide ends on (-1: none).</summary>
    public int UnpitchedSlideTo { get; init; } = -1;
    /// <summary>Where the note slides to, pitched or not (the pitched slide when both are set); -1: no slide.</summary>
    public int SlideTarget => SlideTo >= 0 ? SlideTo : UnpitchedSlideTo;
    /// <summary>The largest bend in semitones (0: none); the curve is in <see cref="Bend"/>.</summary>
    public double MaxBend { get; init; }
    /// <summary>Both are bent, at one fret: struck together they are a double-stop bend (two fingers side by side
    /// push them, whatever one finger the chart writes for the pair).</summary>
    public bool BentWith(in GuitarNote other) => MaxBend > 0 && other.MaxBend > 0 && Fret == other.Fret;
    public BendPoint[]? Bend { get; init; }
    /// <summary>Fretting finger 1–4 (index–pinky), 0 thumb, -1 unknown.</summary>
    public int Finger { get; init; } = -1;
    /// <summary>How the note is picked, when the chart says.</summary>
    public Stroke Stroke { get; init; }
    /// <summary>The finger that plucks it, when the chart says.</summary>
    public Pluck Pluck { get; init; }
    /// <summary>Index into <see cref="GuitarPart.Chords"/> when this note belongs to a chord, else -1.</summary>
    public int Chord { get; init; } = -1;

    public bool Has(Technique t) => (Techniques & t) != 0;

    /// <summary>A bend whose first point comes this soon after the attack starts there: the string is up when struck.</summary>
    public const double PreBendWithin = 0.01;

    /// <summary>Bent before it is struck: the bend's first point, at the attack, is above the fretted pitch.</summary>
    public bool PreBent => Bend is { Length: > 0 } bend && bend[0].Time <= Time + PreBendWithin && bend[0].Semitones > 0;

    /// <summary>How far a pre-bent note is bent when struck, semitones (0: not pre-bent).</summary>
    public double PreBend => PreBent ? Bend![0].Semitones : 0;

    /// <summary>
    /// The bend in semitones at <paramref name="time"/>, as the highway draws it, the synth plays it and the lessons
    /// measure against: eased between the chart's points (a string rises and settles, it doesn't move in straight
    /// lines). A bend whose first point comes after the attack rises to it over a moment before; a bend without a
    /// curve rises to its largest value early in the sustain. Before the attack: 0 (a pre-bend: already up).
    /// </summary>
    public double BendAt(double time)
    {
        if (Bend is not { Length: > 0 } bend)
            return MaxBend <= 0 ? 0 : MaxBend * Easing.Smooth((time - Time) / Math.Max(1e-3, Math.Min(BendRiseLongest, Sustain / 3)));
        var first = bend[0];
        if (time <= first.Time)
        {
            if (PreBent) return first.Semitones;
            if (first.Time <= Time + PreBendWithin) return 0;
            var rise = Math.Min(BendRiseBefore, first.Time - Time);
            return first.Semitones * Easing.Smooth((time - (first.Time - rise)) / rise);
        }
        for (var i = 1; i < bend.Length; i++)
        {
            if (time <= bend[i].Time)
            {
                var (a, b) = (bend[i - 1], bend[i]);
                return a.Semitones + (b.Semitones - a.Semitones) * Easing.Smooth((time - a.Time) / Math.Max(1e-6, b.Time - a.Time));
            }
        }

        return bend[^1].Semitones;
    }

    /// <summary>Slides to a fretted note over a sustain (a slide to the open string isn't drawn or played as one).</summary>
    public bool Slides => SlideTarget > 0 && Sustain > 0;

    /// <summary>How far along its slide the note is at <paramref name="time"/> (0 at the attack, 1 at the target): it
    /// waits a moment, glides and settles (<see cref="Easing.Slide"/>) over the sustain. 0 for a note that doesn't slide.</summary>
    public double SlideShare(double time) => Slides ? Easing.Slide((time - Time) / Sustain) : 0;

    /// <summary>The fret the note sounds from at <paramref name="time"/>, moved along by its slide.</summary>
    public double FretAt(double time) => Fret + (SlideTarget - Fret) * SlideShare(time);

    /// <summary>A vibrato's rate (Hz), the time it swells in over (s), and how far the string is pushed at the top of a
    /// swing (semitones).</summary>
    public const double VibratoHz = 5.5, VibratoSwell = 0.2, VibratoDepth = 0.4;

    /// <summary>
    /// How far a vibrato pushes the string at <paramref name="time"/>, 0 to 1 (of <see cref="VibratoDepth"/>): small
    /// bends that swell in as the hand starts shaking, pushing the string up and letting it back (a string is only ever
    /// pushed one way). 0 for a note without vibrato.
    /// </summary>
    public double VibratoAt(double time)
    {
        if (!Has(Technique.Vibrato)) return 0;
        var since = time - Time;
        return Easing.Smooth(since / VibratoSwell) * 0.5 * (1 - Math.Cos(since * Math.PI * 2 * VibratoHz));
    }

    /// <summary>A bend without a curve reaches its top within this (or a third of the sustain); one whose first point
    /// comes after the attack rises to it over this before it, seconds.</summary>
    private const double BendRiseLongest = 0.15, BendRiseBefore = 0.12;
}
