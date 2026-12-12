namespace RiffRind.Music.Guitar;

/// <summary>
/// A way of playing with the fingers of the picking hand, as a set of weights (docs/fingering.md, section 4). Fingers
/// are 0 the thumb (p), 1 the index (i), 2 the middle (m), 3 the ring finger (a). Costs are relative to each other
/// only; all [EST] but the rules they stand for.
/// </summary>
public sealed record PluckStyle
{
    public required string Id { get; init; }
    /// <summary>Per finger: what a note costs on it (a finger that doesn't play: <see cref="float.PositiveInfinity"/>).</summary>
    public required float[] Use { get; init; }
    /// <summary>A finger away from its home string, per string (the thumb: above its bass strings).</summary>
    public required float Away { get; init; }
    /// <summary>The same finger again at once (at no time between; nothing after <see cref="Quick"/> seconds): a
    /// finger, and the thumb, which repeats more gladly.</summary>
    public required float Repeat { get; init; }
    public required float ThumbRepeat { get; init; }
    /// <summary>Changing strings with the fingers crossed (the index on the higher string of the two).</summary>
    public required float Crossed { get; init; }
    /// <summary>Going to the next lower string a finger just plucked rakes on with the same finger (a bass's rest strokes).</summary>
    public bool Rakes { get; init; }
    /// <summary>A plucking finger comes to rest on the next lower string.</summary>
    public bool RestStrokes { get; init; }
    /// <summary>The ring and little finger rest on the guitar's top.</summary>
    public bool Braced { get; init; }

    /// <summary>Notes of one finger closer than this (seconds) are a repeat.</summary>
    public const double Quick = 0.3;

    /// <summary>The classical hand: p on the bass strings, i, m and a a string each, free strokes (Niedt).</summary>
    public static PluckStyle Classical { get; } = new()
    {
        Id = "classical",
        Use = [0, 0, 0, 0.15f],
        Away = 0.5f,
        Repeat = 2,
        ThumbRepeat = 0.4f,
        Crossed = 0.6f,
    };

    /// <summary>Thumb and two fingers, the others braced on the top: Travis picking, and how Mark Knopfler plays
    /// (Guitar Player, 1984: the thumb on the low strings and the downbeats, rolls of p, i and m).</summary>
    public static PluckStyle ThumbAndTwo { get; } = new()
    {
        Id = "thumb-and-two",
        Use = [0, 0, 0, 1.5f],
        Away = 0.25f,
        Repeat = 2,
        ThumbRepeat = 0.3f,
        Crossed = 0.6f,
        Braced = true,
    };

    /// <summary>A bass: index and middle finger alternate and come to rest on the next string, raking on downward.</summary>
    public static PluckStyle Bass { get; } = new()
    {
        Id = "bass",
        Use = [float.PositiveInfinity, 0, 0, float.PositiveInfinity],
        Away = 0,
        Repeat = 2,
        ThumbRepeat = 0,
        Crossed = 0.6f,
        Rakes = true,
        RestStrokes = true,
    };
}
