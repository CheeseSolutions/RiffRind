namespace Fretbuzz.Music.Keyboard;

/// <summary>
/// How far apart a hand's fingers reach along the keys: for every pair of fingers the spans that are practical
/// (possible at a tempo), comfortable and relaxed, at their least and at their most. The table of Parncutt, Sloboda,
/// Clarke, Raekallio and Desain (1997; docs/keyboard-hands.md, section 1), in semitones as they give it, for a hand
/// of a size. Fingers are 1 the thumb to 5 the little finger. A span is counted outward: from the thumb's side of
/// the hand toward the little finger's (up the keys for the right hand, down for the left), so one table is both
/// hands'. A negative span is a crossing: the thumb under a finger, or a finger over the thumb.
/// </summary>
public sealed record KeyReach
{
    /// <summary>The spans of a pair of fingers, from the first to the second, outward, in semitones.</summary>
    public readonly record struct Span(double MinPrac, double MinComf, double MinRel, double MaxRel, double MaxComf, double MaxPrac)
    {
        /// <summary>The same pair the other way round.</summary>
        public Span Reversed => new(-MaxPrac, -MaxComf, -MaxRel, -MinRel, -MinComf, -MinPrac);
        public bool Practical(double span) => span >= MinPrac && span <= MaxPrac;
        public bool Comfortable(double span) => span >= MinComf && span <= MaxComf;
        public bool Relaxed(double span) => span >= MinRel && span <= MaxRel;
    }

    // Pairs 1-2, 1-3, 1-4, 1-5, 2-3, 2-4, 2-5, 3-4, 3-5, 4-5 of a medium hand. [R]
    private static readonly Span[] Medium =
    [
        new(-5, -3, 1, 5, 8, 10), new(-4, -2, 3, 7, 10, 12), new(-3, -1, 5, 9, 12, 14), new(-1, 1, 7, 10, 13, 15),
        new(1, 1, 1, 2, 3, 5), new(1, 1, 3, 4, 5, 7), new(2, 2, 5, 6, 8, 10),
        new(1, 1, 1, 2, 2, 4), new(1, 1, 3, 4, 5, 7),
        new(1, 1, 1, 2, 3, 5),
    ];
    private static readonly int[] First = [0, 0, 4, 7, 9];

    public HandSize Size { get; private init; } = HandSize.Medium;
    private readonly Span[] _spans = Medium;

    public static KeyReach Of(HandSize? size = null) => size is null or HandSize.Medium ? Usual : new(size.Value);
    private static KeyReach Usual { get; } = new(HandSize.Medium);

    private KeyReach(HandSize size)
    {
        Size = size;
        if (size == HandSize.Medium) return;
        // A bigger hand reaches further and crosses further; the least two fingers side by side need is a key
        // whatever the hand. (The paper's table is one hand's: the scaling is [EST].)
        var by = size.Scale();
        _spans = [.. Medium.Select(s => new Span(s.MinPrac < 0 ? s.MinPrac * by : s.MinPrac, s.MinComf < 0 ? s.MinComf * by : s.MinComf,
            s.MinRel > 1 ? s.MinRel * by : s.MinRel, s.MaxRel * by, s.MaxComf * by, s.MaxPrac * by))];
    }

    /// <summary>The spans from finger <paramref name="from"/> to finger <paramref name="to"/> (1 to 5, not the same),
    /// outward.</summary>
    public Span Between(int from, int to) => from < to ? _spans[First[from - 1] + to - from - 1] : _spans[First[to - 1] + from - to - 1].Reversed;

    /// <summary>The widest a hand takes at once: thumb to little finger at their practical most (semitones).</summary>
    public double Widest => Between(1, 5).MaxPrac;

    /// <summary>How far outward key <paramref name="to"/> is from key <paramref name="from"/> for a hand (semitones):
    /// up the keys for the right hand, down them for the left.</summary>
    public static int Outward(int from, int to, bool rightHand) => rightHand ? to - from : from - to;
}
