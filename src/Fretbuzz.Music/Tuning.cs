namespace Fretbuzz.Music;

public enum Instrument { Guitar, Bass }

/// <summary>An instrument tuning: string pitches from the lowest string to the highest (instruments are data).</summary>
public sealed record Tuning(string Name, Instrument Instrument, int[] Strings, bool IsCustom = false)
{
    public int StringCount => Strings.Length;

    /// <summary>Unique, stable key for settings.</summary>
    public string Id => $"{(IsCustom ? "custom" : Instrument.ToString().ToLowerInvariant())}{StringCount}:{Name}";

    /// <summary>"E2 A2 D3 G3 B3 E4"</summary>
    public string Describe(bool flats = false, bool signs = false) => string.Join(' ', Strings.Select(n => Notes.Name(n, flats, signs)));

    /// <summary>Uses flat names when the tuning contains a lowered pitch class that reads better as a flat (Eb standard).</summary>
    public bool PrefersFlats => Name.Contains("down", StringComparison.OrdinalIgnoreCase) || Name.Contains("Eb", StringComparison.Ordinal);

    public bool Equals(Tuning? other) => other is not null && Name == other.Name && Instrument == other.Instrument &&
                                         IsCustom == other.IsCustom && Strings.AsSpan().SequenceEqual(other.Strings);

    public override int GetHashCode() => HashCode.Combine(Name, Instrument, IsCustom, Strings.Length);

    /// <summary>The string whose pitch is closest (in cents) to <paramref name="frequency"/>, and the offset in cents.</summary>
    public (int StringIndex, double Cents) Nearest(double frequency, double a4 = 440)
    {
        var bestIndex = 0;
        var bestCents = double.MaxValue;
        for (var i = 0; i < Strings.Length; i++)
        {
            var cents = Notes.Cents(frequency, Notes.Frequency(Strings[i], a4));
            if (Math.Abs(cents) < Math.Abs(bestCents)) { bestCents = cents; bestIndex = i; }
        }
        return (bestIndex, bestCents);
    }

    public static Tuning Parse(string name, Instrument instrument, string notes, bool isCustom = false) =>
        new(name, instrument, notes.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Notes.Parse).ToArray(), isCustom);
}

public static class TuningPresets
{
    public static readonly IReadOnlyList<Tuning> All =
    [
        Tuning.Parse("Standard", Instrument.Guitar, "E2 A2 D3 G3 B3 E4"),
        Tuning.Parse("Half-step down", Instrument.Guitar, "Eb2 Ab2 Db3 Gb3 Bb3 Eb4"),
        Tuning.Parse("Full-step down", Instrument.Guitar, "D2 G2 C3 F3 A3 D4"),
        Tuning.Parse("Drop D", Instrument.Guitar, "D2 A2 D3 G3 B3 E4"),
        Tuning.Parse("Drop C#", Instrument.Guitar, "C#2 G#2 C#3 F#3 A#3 D#4"),
        Tuning.Parse("Drop C", Instrument.Guitar, "C2 G2 C3 F3 A3 D4"),
        Tuning.Parse("Drop B", Instrument.Guitar, "B1 F#2 B2 E3 G#3 C#4"),
        Tuning.Parse("Open G", Instrument.Guitar, "D2 G2 D3 G3 B3 D4"),
        Tuning.Parse("Open D", Instrument.Guitar, "D2 A2 D3 F#3 A3 D4"),
        Tuning.Parse("Open E", Instrument.Guitar, "E2 B2 E3 G#3 B3 E4"),
        Tuning.Parse("DADGAD", Instrument.Guitar, "D2 A2 D3 G3 A3 D4"),
        Tuning.Parse("7-string standard", Instrument.Guitar, "B1 E2 A2 D3 G3 B3 E4"),
        Tuning.Parse("7-string drop A", Instrument.Guitar, "A1 E2 A2 D3 G3 B3 E4"),
        Tuning.Parse("8-string standard", Instrument.Guitar, "F#1 B1 E2 A2 D3 G3 B3 E4"),
        Tuning.Parse("8-string drop E", Instrument.Guitar, "E1 B1 E2 A2 D3 G3 B3 E4"),
        Tuning.Parse("Standard", Instrument.Bass, "E1 A1 D2 G2"),
        Tuning.Parse("Half-step down", Instrument.Bass, "Eb1 Ab1 Db2 Gb2"),
        Tuning.Parse("Drop D", Instrument.Bass, "D1 A1 D2 G2"),
        Tuning.Parse("5-string standard", Instrument.Bass, "B0 E1 A1 D2 G2"),
        Tuning.Parse("6-string standard", Instrument.Bass, "B0 E1 A1 D2 G2 C3"),
    ];

    public static Tuning Default => All[0];

    /// <summary>The standard tuning of <paramref name="instrument"/> (six strings, four on a bass).</summary>
    public static Tuning Standard(Instrument instrument) => instrument == Instrument.Bass ? All.First(t => t.Instrument == Instrument.Bass) : Default;

    /// <summary>
    /// The standard tuning of <paramref name="instrument"/> with <paramref name="strings"/> strings (a guitar 6–8, a
    /// bass 4–6; other counts: the plain standard), as a new array of MIDI pitches, lowest string first.
    /// </summary>
    public static int[] StandardPitches(Instrument instrument, int strings)
    {
        var standard = Standard(instrument);
        if (strings == standard.StringCount) return [.. standard.Strings];
        foreach (var t in All)
            if (t.Instrument == instrument && t.StringCount == strings && t.Name.EndsWith("standard", StringComparison.Ordinal))
                return [.. t.Strings];
        return [.. standard.Strings];
    }

    /// <summary>The preset called <paramref name="name"/> for <paramref name="instrument"/>.</summary>
    public static Tuning Named(Instrument instrument, string name) => All.First(t => t.Instrument == instrument && t.Name == name);

    /// <summary>
    /// The preset <paramref name="strings"/> are tuned like, whatever low strings an extended-range instrument adds
    /// (a seven-string guitar in standard is "Standard"; its top six are compared): one of the six- (four-) string
    /// presets, or null when it is none of them.
    /// </summary>
    public static Tuning? Like(Instrument instrument, IReadOnlyList<int> strings)
    {
        var count = Standard(instrument).StringCount;
        if (strings.Count < count) return null;
        foreach (var p in All)
        {
            if (p.Instrument != instrument || p.StringCount != count) continue;
            var same = true;
            for (var i = 0; i < count && same; i++) same = strings[strings.Count - count + i] == p.Strings[i];
            if (same) return p;
        }
        return null;
    }

    /// <summary>"Drop D", "Half-step down"... when the strings are a preset's, else the notes ("D2 A2 D3 ...").</summary>
    public static string NameOf(Instrument instrument, ReadOnlySpan<int> strings)
    {
        foreach (var p in All) if (p.Instrument == instrument && p.Strings.AsSpan().SequenceEqual(strings)) return p.Name;
        var names = new string[strings.Length];
        for (var i = 0; i < names.Length; i++) names[i] = Notes.Name(strings[i], signs: true);
        return string.Join(' ', names);
    }
}
