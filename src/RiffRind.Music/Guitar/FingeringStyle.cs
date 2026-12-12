namespace RiffRind.Music.Guitar;

/// <summary>
/// A school of fingering as a set of weights (docs/fingering.md, section 2, "Rock against classical"): what each
/// finger costs to use, which finger bends, which lies across strings, how gladly one finger rolls from a string to
/// the next. Costs are in the planner's unit (a shift of the hand at leisure is about 2). All [EST] but the order of
/// the fingers' weights (Hori 2016: 0.35, 0.30, 0.25, 0.10 from index to little finger).
/// </summary>
public sealed record FingeringStyle
{
    public required string Id { get; init; }
    /// <summary>Per finger (index 0 unused, then 1 to 4): what a note costs on it.</summary>
    public required float[] Use { get; init; }
    /// <summary>Per finger: what a bend of a semitone costs on it (the ring finger bends, the others stand behind it).</summary>
    public required float[] Bend { get; init; }
    /// <summary>Per finger: what lying across two strings costs it.</summary>
    public required float[] Barre { get; init; }
    /// <summary>What share of a hop to another string a roll costs (one finger going to the next string at its fret).</summary>
    public required float Roll { get; init; }
    /// <summary>What the ring finger costs on the little finger's fret where it reaches without a stretch (the rock
    /// hand's reach; the classical school keeps a finger per fret).</summary>
    public required float RingReach { get; init; }
    /// <summary>The thumb comes over the top of the neck for bends and vibrato (and may fret the lowest string).</summary>
    public required bool ThumbOver { get; init; }

    /// <summary>Electric and steel-string playing: the little finger spared, bends and rolls at home.</summary>
    public static FingeringStyle Rock { get; } = new()
    {
        Id = "rock",
        Use = [0, 0, 0.03f, 0.06f, 0.35f],
        Bend = [0, 0.8f, 0.3f, 0, 1.4f],
        Barre = [0, 0.15f, 0.65f, 0.50f, 1.8f],
        Roll = 0.4f,
        RingReach = 0,
        ThumbOver = true,
    };

    /// <summary>The classical school: four equal fingers as far as a hand allows, bends rare, a finger per string.</summary>
    public static FingeringStyle Classical { get; } = new()
    {
        Id = "classical",
        Use = [0, 0, 0.03f, 0.06f, 0.10f],
        Bend = [0, 0.6f, 0.3f, 0.2f, 1.2f],
        Barre = [0, 0.15f, 0.9f, 0.9f, 2.2f],
        Roll = 0.8f,
        RingReach = 0.3f,
        ThumbOver = false,
    };

    public static IReadOnlyList<FingeringStyle> All { get; } = [Rock, Classical];
    public static FingeringStyle Find(string? id) => All.FirstOrDefault(s => s.Id == id) ?? Rock;
}
