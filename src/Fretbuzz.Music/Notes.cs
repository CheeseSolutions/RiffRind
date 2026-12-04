using System.Globalization;

namespace Fretbuzz.Music;

/// <summary>Equal-temperament note math. Notes are MIDI numbers (A4 = 69, E2 = 40, B0 = 23).</summary>
public static class Notes
{
    private static readonly string[] Sharps = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] Flats = ["C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"];
    private static readonly string[] SharpSigns = ["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];
    private static readonly string[] FlatSigns = ["C", "D♭", "D", "E♭", "E", "F", "G♭", "G", "A♭", "A", "B♭", "B"];

    public static double Frequency(double midi, double a4 = 440) => a4 * Math.Pow(2, (midi - 69) / 12.0);

    public static double Midi(double frequency, double a4 = 440) => 69 + 12 * Math.Log2(frequency / a4);

    public static double Cents(double frequency, double targetFrequency) => 1200 * Math.Log2(frequency / targetFrequency);

    /// <summary>The frequency ratio of <paramref name="cents"/> (1200 to the octave): the inverse of <see cref="Cents"/>.</summary>
    public static double Ratio(double cents) => Math.Pow(2, cents / 1200.0);

    /// <param name="signs">♯ and ♭ instead of # and b: for showing with a font that has them, not for storing.</param>
    public static string Name(int midi, bool flats = false, bool signs = false) =>
        PitchClass(midi, flats, signs) + (midi / 12 - 1).ToString(CultureInfo.InvariantCulture);

    /// <inheritdoc cref="Name"/>
    public static string PitchClass(int midi, bool flats = false, bool signs = false) =>
        (signs ? flats ? FlatSigns : SharpSigns : flats ? Flats : Sharps)[((midi % 12) + 12) % 12];

    /// <summary>Parses "E2", "C#3", "Eb1", "F#1", "B0" (case-insensitive letter; ♯ and ♭ too).</summary>
    private const string LetterNames = "CDEFGAB";
    private static readonly int[] LetterPitches = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>
    /// <paramref name="pitchClass"/> spelled with the letter <paramref name="letters"/> above <paramref name="from"/>'s
    /// ("A♯" for a fifth above "D♯"); null when that takes two accidentals.
    /// </summary>
    public static string? Above(string from, int pitchClass, int letters, bool signs = true)
    {
        var letter = LetterNames.IndexOf(from[0]);
        if (letter < 0) return null;
        letter = (letter + letters) % 7;
        var shift = ((pitchClass - LetterPitches[letter]) % 12 + 18) % 12 - 6;
        if (Math.Abs(shift) > 1) return null;
        return LetterNames[letter] + (shift switch { < 0 => signs ? "♭" : "b", > 0 => signs ? "♯" : "#", _ => "" });
    }

    public static int Parse(string name)
    {
        var s = name.Trim();
        if (s.Length < 2) throw new FormatException($"Not a note: '{name}'.");
        var pc = char.ToUpperInvariant(s[0]) switch
        {
            'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, 'B' => 11,
            _ => throw new FormatException($"Not a note: '{name}'."),
        };
        var i = 1;
        for (; i < s.Length && s[i] is '#' or 'b' or '♯' or '♭'; i++) pc += s[i] is '#' or '♯' ? 1 : -1;
        if (!int.TryParse(s.AsSpan(i), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var octave))
            throw new FormatException($"Not a note: '{name}'.");
        return (octave + 1) * 12 + pc;
    }
}
