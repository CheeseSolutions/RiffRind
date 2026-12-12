using RiffRind.Charts;
using RiffRind.Charts.Guitar;

namespace RiffRind.Views;

/// <summary>
/// The sentences the views write into the picture, each a whole template with named places ("next: {name} in
/// {seconds}s"), so a translation can order them as its language does. The app builds them from its string table;
/// <see cref="English"/> is for the tools and tests that draw without one. <see cref="Fill"/> writes one without
/// allocating (the views write every frame).
/// </summary>
/// <param name="NextSection">{name}, {seconds}.</param>
/// <param name="FirstNote">{seconds}.</param>
/// <param name="Score">{percent}, {notes}.</param>
/// <param name="Early">{ms}; so <paramref name="Late"/>.</param>
/// <param name="DownTo">{from}, {to}; so <paramref name="UpTo"/> and <paramref name="Between"/>.</param>
/// <param name="AtFret">{range}, {fret}.</param>
/// <param name="AtFrets">{range}, {low}, {high}.</param>
/// <param name="Arpeggio">{name}.</param>
public sealed record ViewTexts(string NextSection, string FirstNote, string Score, string Miss, string Early, string Late,
    string DownTo, string UpTo, string Between, string AtFret, string AtFrets, string Arpeggio)
{
    public static ViewTexts English { get; } = new("next: {name} in {seconds}s", "first note in {seconds}s", "streak   {percent}% of {notes}",
        "MISS", "early {ms} ms", "late {ms} ms", "{from} down to {to}", "{from} up to {to}", "{from} to {to}",
        "{range} · fret {fret}", "{range} · frets {low}–{high}", "{name} arpeggio");

    /// <summary>Where a passage runs, in words: "A4 down to E3"; on a guitar's neck also "· frets 5–8".</summary>
    public string Describe(PhraseRange r, PhraseNeck? neck = null)
    {
        string Note(int midi) => Music.Notes.Name(midi, r.Flats, signs: true);
        var range = r.Last < r.First ? Filled(DownTo, "from", Note(r.First), "to", Note(r.Last))
            : r.Last > r.First ? Filled(UpTo, "from", Note(r.First), "to", Note(r.Last))
            : Filled(Between, "from", Note(r.Low), "to", Note(r.High));
        if (neck is not { HandStays: true } n) return range;
        return n.LowFret == n.HighFret ? Filled(AtFret, "range", range, "fret", $"{n.LowFret}")
            : Filled(AtFrets, "range", range, "low", $"{n.LowFret}", "high", $"{n.HighFret}");
    }

    /// <summary>A template with its places filled, as a string (for texts made once per chart).</summary>
    public static string Filled(string template, string a, ReadOnlySpan<char> aValue, string b = "", ReadOnlySpan<char> bValue = default, string c = "", ReadOnlySpan<char> cValue = default)
    {
        Span<char> to = stackalloc char[256];
        return new string(to[..Fill(to, template, a, aValue, b, bValue, c, cValue)]);
    }

    /// <summary>
    /// Writes <paramref name="template"/> into <paramref name="to"/> with "{a}" replaced by <paramref name="aValue"/>
    /// (and so on), and returns how many characters it wrote (what doesn't fit is cut off). A place the template names
    /// that isn't given stays as it is written. Nothing is allocated.
    /// </summary>
    public static int Fill(Span<char> to, string template, string a, ReadOnlySpan<char> aValue, string b = "", ReadOnlySpan<char> bValue = default, string c = "", ReadOnlySpan<char> cValue = default)
    {
        var n = 0;
        var rest = template.AsSpan();
        while (rest.Length > 0 && n < to.Length)
        {
            var open = rest.IndexOf('{');
            var close = open < 0 ? -1 : rest[open..].IndexOf('}');
            if (close < 0) { n += Put(to[n..], rest); break; }
            n += Put(to[n..], rest[..open]);
            var name = rest.Slice(open + 1, close - 1);
            var value = name.SequenceEqual(a) ? aValue : b.Length > 0 && name.SequenceEqual(b) ? bValue : c.Length > 0 && name.SequenceEqual(c) ? cValue : rest.Slice(open, close + 1);
            n += Put(to[n..], value);
            rest = rest[(open + close + 1)..];
        }
        return n;

        static int Put(Span<char> to, ReadOnlySpan<char> text)
        {
            var count = Math.Min(to.Length, text.Length);
            text[..count].CopyTo(to);
            return count;
        }
    }
}
