namespace Fretbuzz.Music.Keyboard;

/// <summary>
/// A stretch of a keyboard as it is built: which keys are white and black and where each lies across it. The unit is
/// one white key's width; a key's place is its left edge from the left edge of the stretch's first white key. One
/// source for the keys drawn, the lanes notes come along and the picture of the computer's key rows.
/// </summary>
public readonly struct KeyLayout
{
    /// <summary>A black key's width in white keys (13.7 mm of 23.5 mm on a piano).</summary>
    public const double BlackWidth = 0.58;
    /// <summary>The usual sizes: 25, 37, 49, 61, 76 and 88 keys, with the key each starts on (MIDI).</summary>
    public static readonly (int Keys, int Lowest)[] Sizes = [(25, 48), (37, 48), (49, 36), (61, 36), (76, 28), (88, 21)];
    /// <summary>A grand piano's range.</summary>
    public const int PianoLowest = 21, PianoHighest = 108;

    /// <summary>Where a black key sits over the gap of the two white keys around it: its middle's offset from their
    /// border, in white keys. C♯ and F♯ lean left, D♯ and A♯ right, as on a piano.</summary>
    private static readonly double[] Lean = [0, -0.08, 0, 0.08, 0, 0, -0.1, 0, 0, 0, 0.1, 0];
    private static readonly bool[] Blacks = [false, true, false, true, false, false, true, false, true, false, true, false];
    /// <summary>White keys below each pitch class within its octave.</summary>
    private static readonly int[] WhitesBelow = [0, 1, 1, 2, 2, 3, 4, 4, 5, 5, 6, 6];

    /// <summary>The lowest and highest key (MIDI), both white.</summary>
    public int Lowest { get; }
    public int Highest { get; }

    /// <summary>The stretch from <paramref name="lowest"/> to <paramref name="highest"/>, grown to end on white keys.</summary>
    public KeyLayout(int lowest, int highest)
    {
        if (highest < lowest) highest = lowest;
        Lowest = IsBlack(lowest) ? lowest - 1 : lowest;
        Highest = IsBlack(highest) ? highest + 1 : highest;
    }

    /// <summary>The stretch that holds <paramref name="lowest"/>..<paramref name="highest"/> in whole octaves from C,
    /// at least <paramref name="octaves"/> of them.</summary>
    public static KeyLayout Octaves(int lowest, int highest, int octaves = 2)
    {
        var from = Floor(lowest, 12) * 12;
        var to = Math.Max((Floor(highest, 12) + 1) * 12, from + octaves * 12);
        return new KeyLayout(from, to);
    }

    public static bool IsBlack(int pitch) => Blacks[Mod(pitch)];

    public int Count => Highest - Lowest + 1;
    /// <summary>How wide the stretch is, in white keys.</summary>
    public double Width => Whites(Highest) - Whites(Lowest) + 1;
    public bool Has(int pitch) => pitch >= Lowest && pitch <= Highest;

    /// <summary>A key's left edge.</summary>
    public double Left(int pitch) => IsBlack(pitch)
        ? Whites(pitch) - Whites(Lowest) + Lean[Mod(pitch)] - BlackWidth / 2
        : Whites(pitch) - Whites(Lowest);

    public double WidthOf(int pitch) => IsBlack(pitch) ? BlackWidth : 1;
    public double Center(int pitch) => Left(pitch) + WidthOf(pitch) / 2;

    /// <summary>White keys below a pitch, counted from MIDI 0. For a black key: those below the white key above it.</summary>
    private static int Whites(int pitch) => Floor(pitch, 12) * 7 + WhitesBelow[Mod(pitch)];
    private static int Mod(int pitch) => ((pitch % 12) + 12) % 12;
    private static int Floor(int a, int b) => (int)Math.Floor((double)a / b);
}
