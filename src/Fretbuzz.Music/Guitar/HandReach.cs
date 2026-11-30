namespace Fretbuzz.Music.Guitar;

/// <summary>A hand's size, for <see cref="HandReach.RealHand"/>: where on a guitar's neck "a finger per fret and one more"
/// is exactly its stretch (small: the 5th fret, index to little finger about 100 mm; medium: the 3rd, 112 mm; large: the
/// 1st, 126 mm).</summary>
public enum HandSize { Small, Medium, Large }

/// <summary>
/// How far apart a fretting hand's fingers reach, the rule <see cref="FretHand.Fits(int, int, int, int, HandReach)"/>
/// and the planner of a whole chart (Game's <c>FingeringPlanner</c>, <c>HandMotion</c>) work with.
/// <list type="bullet">
/// <item><see cref="Frets"/>: in frets, the same anywhere on the neck: a finger per fret, and one more by stretching.</item>
/// <item><see cref="RealHand"/>: in millimetres on a real neck of the instrument's scale. The hand spans what the fret
/// rule gives at its <see cref="ReferenceFret"/> on a guitar; nearer the nut, where frets are wider, that is fewer
/// frets, up the neck more (at most <see cref="MostBeyond"/> past the fret rule). On a bass's longer neck the same hand
/// covers less: index to little finger over two frets low on the neck, the bass player's 1-2-4.</item>
/// </list>
/// </summary>
public sealed record HandReach
{
    /// <summary>A finger per fret and one more, anywhere (the classic rule, the default).</summary>
    public static HandReach Frets { get; } = new();

    /// <summary>Nut to bridge, millimetres (0: <see cref="Frets"/>).</summary>
    public double ScaleLength { get; private init; }

    /// <summary>The fret where this hand stretches exactly a finger per fret and one more, on a guitar.</summary>
    public int ReferenceFret { get; private init; }

    public bool Real => ScaleLength > 0;

    /// <summary>The scale lengths of a common guitar (25.5") and bass (34"), millimetres.</summary>
    public const double GuitarScale = 648, BassScale = 864;

    /// <summary>
    /// A real hand of <paramref name="size"/> on the neck of <paramref name="instrument"/> (see <see cref="HandSize"/>).
    /// </summary>
    public static HandReach RealHand(Instrument instrument, HandSize size) => new()
    {
        ScaleLength = instrument == Instrument.Bass ? BassScale : GuitarScale,
        ReferenceFret = size switch { HandSize.Small => 5, HandSize.Large => 1, _ => 3 },
    };

    /// <summary>How far a hand of <paramref name="size"/> stretches from its index to its little finger, millimetres
    /// (<see cref="HandSize"/>); the ghost hand is drawn in proportion.</summary>
    public static double Stretch(HandSize size) => size switch { HandSize.Small => 100, HandSize.Large => 126, _ => 112 };

    /// <summary>The most frets past the fret rule a real hand reaches high up the neck.</summary>
    public const int MostBeyond = 2;

    /// <summary>Where fret <paramref name="fret"/>'s wire is on a neck of <paramref name="scale"/>, millimetres from the nut.</summary>
    public static double Wire(double scale, double fret) => scale * (1 - Math.Pow(2, -fret / 12));

    /// <summary>Millimetres between fingers on <paramref name="low"/> and <paramref name="frets"/> frets higher on this neck.</summary>
    private double Span(int low, int frets) => Span(ScaleLength, low, frets);

    private static double Span(double scale, int low, int frets) => Wire(scale, Math.Max(low, 1) + frets) - Wire(scale, Math.Max(low, 1));

    /// <summary>What the hand spans over <paramref name="frets"/> frets at its reference fret on a guitar, millimetres.</summary>
    private double HandSpan(int frets) => Span(GuitarScale, ReferenceFret, frets) + 1e-9;

    /// <summary>
    /// The most frets two fingers <paramref name="apart"/> fingers apart reach, the lower of them on
    /// <paramref name="lowFret"/>. In frets: <see cref="FretHand.Reach"/>. On a real neck: as many as fit in the span
    /// the fret rule gives at the reference fret; at least one when the fingers differ.
    /// </summary>
    public int Most(int lowFret, int apart)
    {
        if (!Real) return FretHand.Reach(apart);
        if (apart == 0) return 0;
        var span = HandSpan(FretHand.Reach(apart));
        var frets = 1;
        while (frets < FretHand.Reach(apart) + MostBeyond && Span(lowFret, frets + 1) <= span) frets++;
        return frets;
    }

    /// <summary>
    /// Whether fingers <paramref name="apart"/> apart, <paramref name="frets"/> frets apart from
    /// <paramref name="lowFret"/>, are stretched (what a planner charges for): more frets than fingers apart, and on a
    /// real neck also wider than a finger per fret at the hand's reference fret (high up, where frets are narrow, a
    /// fret more is no stretch). A finger per fret near the nut isn't charged: what the hand can't reach is left out by
    /// <see cref="Most"/>.
    /// </summary>
    public bool Stretches(int lowFret, int apart, int frets) =>
        frets > apart && (!Real || Span(lowFret, frets) > HandSpan(apart));
}
