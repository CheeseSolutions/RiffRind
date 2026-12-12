namespace RiffRind.Views;

/// <summary>
/// The music symbols a staff is drawn with: their SMuFL codepoints, the font's (<see cref="Render.Font"/> bakes these
/// from Bravura). The one list of them; a symbol not here has no glyph.
/// </summary>
internal static class MusicGlyphs
{
    public const int Brace = 0xE000;
    public const int GClef = 0xE050, FClef = 0xE062;
    /// <summary>Time-signature digit 0; 1 … 9 follow.</summary>
    public const int TimeDigit0 = 0xE080;
    public const int WholeHead = 0xE0A2, HalfHead = 0xE0A3, BlackHead = 0xE0A4;
    public const int Dot = 0xE1E7;
    /// <summary>An eighth's flag on a stem up; down is the next, a 16th's and a 32nd's follow in pairs.</summary>
    public const int Flag8thUp = 0xE240;
    public const int Flat = 0xE260, Natural = 0xE261, Sharp = 0xE262;
    /// <summary>A whole rest; half, quarter, eighth, 16th and 32nd follow.</summary>
    public const int WholeRest = 0xE4E3;

    /// <summary>The flag of a note with <paramref name="beams"/> beams (1 an eighth … 3 a 32nd).</summary>
    public static int Flag(int beams, bool up) => Flag8thUp + 2 * (Math.Clamp(beams, 1, 3) - 1) + (up ? 0 : 1);

    /// <summary>The rest of a written value (1 whole … 1/32).</summary>
    public static int Rest(double value) => WholeRest + Math.Clamp((int)Math.Round(Math.Log2(1 / value)), 0, 5);

    /// <summary>The notehead of a written value: open for a whole and a half note, black for shorter ones.</summary>
    public static int Head(double value) => value >= 1 ? WholeHead : value >= 0.5 ? HalfHead : BlackHead;

    /// <summary>The accidental for an alteration (−1 ♭, 0 ♮, +1 ♯; a double one is written as its single sign).</summary>
    public static int Accidental(int alter) => alter < 0 ? Flat : alter > 0 ? Sharp : Natural;
}
