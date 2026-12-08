namespace Fretbuzz.Music.Notation;

/// <summary>Which notes a staff's lines stand for: the treble (G) clef's E4 … F5, the bass (F) clef's G2 … A3.</summary>
public enum Clef { Treble, Bass }

/// <summary>
/// Where notes go on a five-line staff, the rule every staff view reads. A place on the staff is counted in steps
/// from its bottom line: 0 the bottom line, 1 the space above it, 8 the top line; below the staff it goes negative,
/// above it past 8 (ledger lines on the even places). Octaves are MIDI's: middle C is C4.
/// </summary>
public static class Staff
{
    /// <summary>The places of the bottom, middle and top lines.</summary>
    public const int BottomLine = 0, MiddleLine = 4, TopLine = 8;

    /// <summary>The octave a written note is in: B♯3 sounds as C4 but is written in octave 3.</summary>
    public static int Octave(int midi, Spelling spelling) => FloorDiv(midi - spelling.Alter, 12) - 1;

    /// <summary>A written note's step from C0 (seven to the octave): C4 is 28.</summary>
    public static int Step(int midi, Spelling spelling) => Octave(midi, spelling) * 7 + spelling.Letter;

    /// <summary>The step of the clef's bottom line: E4 on a treble staff, G2 on a bass staff.</summary>
    public static int BottomStep(Clef clef) => clef == Clef.Treble ? 4 * 7 + 2 : 2 * 7 + 4;

    /// <summary>The place on the staff of a note at <paramref name="step"/>.</summary>
    public static int Place(int step, Clef clef) => step - BottomStep(clef);

    /// <summary>The line the clef's symbol stands on (its G or F): the treble clef's second line, the bass clef's fourth.</summary>
    public static int ClefLine(Clef clef) => clef == Clef.Treble ? 2 : 6;

    // The order sharps and flats are written in a key signature, as letters, and where the first of each goes on a
    // treble staff (F♯ on the top line, B♭ on the middle line); a bass staff writes them all a third lower.
    private static readonly int[] SharpLetters = [3, 0, 4, 1, 5, 2, 6], FlatLetters = [6, 2, 5, 1, 4, 0, 3];
    private static readonly int[] SharpPlaces = [8, 5, 9, 6, 3, 7, 4], FlatPlaces = [4, 7, 3, 6, 2, 5, 1];

    /// <summary>
    /// The place of the <paramref name="index"/>th sharp (<paramref name="signature"/> &gt; 0) or flat (&lt; 0) of a key
    /// signature (<see cref="Harmony.Signature"/>) on a staff with <paramref name="clef"/>.
    /// </summary>
    public static int SignaturePlace(int signature, int index, Clef clef) =>
        (signature > 0 ? SharpPlaces : FlatPlaces)[index] - (clef == Clef.Bass ? 2 : 0);

    /// <summary>How a key signature alters <paramref name="letter"/>: +1 sharp, −1 flat, 0 not at all.</summary>
    public static int SignatureAlter(int signature, int letter)
    {
        var count = Math.Min(7, Math.Abs(signature));
        var order = signature > 0 ? SharpLetters : FlatLetters;
        for (var i = 0; i < count; i++) if (order[i] == letter) return Math.Sign(signature);
        return 0;
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
}

/// <summary>
/// The accidentals in force in one bar of one staff: the key signature's, then what was written before in the bar
/// (an accidental holds for its own line or space until the bar line). <see cref="Write"/> says which a note needs.
/// </summary>
public sealed class BarAccidentals
{
    private const int Steps = 128;
    private const int None = int.MinValue;
    private readonly int[] _written = new int[Steps];
    private int _signature;

    public BarAccidentals() => Start(0);

    /// <summary>A new bar under <paramref name="signature"/> (<see cref="Harmony.Signature"/>): what was written is forgotten.</summary>
    public void Start(int signature)
    {
        _signature = signature;
        Array.Fill(_written, None);
    }

    /// <summary>
    /// The accidental to write before a note at <paramref name="step"/> spelled <paramref name="spelling"/> (its
    /// alteration: 0 a natural sign, ±1, ±2), or null when the bar already says it; the note's accidental then holds.
    /// </summary>
    public int? Write(int step, Spelling spelling)
    {
        var inForce = (uint)step < Steps && _written[step] != None ? _written[step] : Staff.SignatureAlter(_signature, spelling.Letter);
        if ((uint)step < Steps) _written[step] = spelling.Alter;
        return inForce == spelling.Alter ? null : spelling.Alter;
    }
}
