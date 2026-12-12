namespace RiffRind.Music;

/// <summary>
/// A note's written name without its octave: a letter (0 C, 1 D … 6 B) and how far it is raised (+1 ♯, +2 𝄪) or
/// lowered (−1 ♭, −2 𝄫). <see cref="Harmony.SpellingOf"/> spells a note in a key.
/// </summary>
public readonly record struct Spelling(int Letter, int Alter)
{
    /// <summary>The letters in order, and the pitch class of each unaltered: the one table of them.</summary>
    internal const string Letters = "CDEFGAB";
    internal static readonly int[] Naturals = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>The pitch class it sounds.</summary>
    public int PitchClass => ((Naturals[Letter] + Alter) % 12 + 12) % 12;

    /// <summary>"B♭", "F♯" (with <paramref name="signs"/> off: "Bb", "F#").</summary>
    public string Name(bool signs = true) => Letters[Letter] + Alter switch
    {
        -2 => signs ? "𝄫" : "bb",
        -1 => signs ? "♭" : "b",
        1 => signs ? "♯" : "#",
        2 => signs ? "𝄪" : "##",
        _ => "",
    };

    /// <summary><paramref name="pitchClass"/> without a key: a natural, else a sharp or (with <paramref name="flats"/>) a flat.</summary>
    public static Spelling Plain(int pitchClass, bool flats)
    {
        var pc = (pitchClass % 12 + 12) % 12;
        var natural = Array.IndexOf(Naturals, pc);
        if (natural >= 0) return new Spelling(natural, 0);
        return flats ? new Spelling(Array.IndexOf(Naturals, (pc + 1) % 12), -1) : new Spelling(Array.IndexOf(Naturals, pc - 1), 1);
    }
}
