using RiffRind.Music;
using static RiffRind.Learn.LessonBuilder;

namespace RiffRind.Learn.Index;

/// <summary>
/// What a lesson looks for in the player's songs (docs/learn.md §7): per section of a part, how much it is about the
/// lesson (<see cref="Weight"/>: 0 not at all, 1 plenty) and the words for it ("12 power chords"), made from the
/// section's facts. <see cref="Chords"/>: only parts that play chords (not a bass).
/// </summary>
public sealed record LinkQuery(string Id, Func<SectionFacts, double> Weight, Func<SectionFacts, Text> What, bool Chords = false)
{
    /// <summary>Techniques that are the query's own subject: not held against a section (<see cref="SectionFacts.Extra"/>).</summary>
    public IReadOnlyCollection<string> Topic { get; init; } = [];
    /// <summary>What the lesson is about, whatever the amount: how a song finds the lesson (<see cref="LessonsAbout"/>).</summary>
    public IReadOnlyList<Subject> Subjects { get; init; } = [];
}

/// <summary>The queries lessons are written with. Their words are shared texts (<c>learn.common.link.*</c>).</summary>
public static class Find
{
    /// <summary>A count of <see cref="SongFacts.Count"/> or a technique's name: matches from <paramref name="min"/>, plenty at three times that.</summary>
    public static LinkQuery Counted(LessonBuilder b, string id, string count, int min, string words, bool chords = false)
    {
        var text = b.Shared("link." + id, words);
        return new LinkQuery(id, s => s.CountOf(count) is var n && n >= min ? Math.Min(1, n / (3.0 * min)) : 0,
            s => text with { Args = [Arg("n", s.CountOf(count))] }, chords)
        { Topic = [count], Subjects = [new(SubjectKind.Technique, count)] };
    }

    /// <summary>Chords of a kind (the suffix: "5", "sus4", "dim", …), from <paramref name="min"/> of them.</summary>
    public static LinkQuery Kind(LessonBuilder b, string id, string[] suffixes, int min, string words)
    {
        var text = b.Shared("link." + id, words);
        int Count(SectionFacts s) => suffixes.Sum(x => s.Kinds.GetValueOrDefault(x));
        return new LinkQuery(id, s => Count(s) is var n && n >= min ? Math.Min(1, n / (3.0 * min)) : 0,
            s => text with { Args = [Arg("n", Count(s))] }, true)
        { Subjects = [.. suffixes.Select(x => new Subject(SubjectKind.Chord, x))] };
    }

    /// <summary>
    /// A section built on these chords: all of them in it; the fewer other chords, the better.
    /// <paramref name="names"/>: as written ("Em"), compared by root and kind.
    /// </summary>
    public static LinkQuery Chords(LessonBuilder b, string id, params string[] names)
    {
        var wanted = names.Select(n => ChordSymbol.Parse(n)!.Value).ToArray();
        var text = b.Shared("link.chords", "{chords}");
        return new LinkQuery(id, s =>
        {
            var heard = s.ChordNames.Select(ChordSymbol.Parse).OfType<ChordSymbol>().ToArray();
            if (heard.Length == 0 || !wanted.All(w => heard.Any(h => h.SameChord(w)))) return 0;
            var others = heard.Count(h => !wanted.Any(h.SameChord));
            return 1.0 / (1 + 0.3 * others);
        }, s => text with { Args = [Arg("chords", string.Join(", ", names))] }, true);
    }

    /// <summary>A progression by degrees ("I IV V"), key-free: the section's chord changes contain it, in any rotation.</summary>
    public static LinkQuery Progression(LessonBuilder b, string id, string numerals)
    {
        var want = LessonsAbout.Split(numerals);
        var text = b.Shared("link.progression", "{numerals} in {key}");
        return new LinkQuery(id, s =>
        {
            var times = LessonsAbout.Times(LessonsAbout.Split(s.Progression), want);
            return times == 0 ? 0 : Math.Min(1, times / 3.0);
        }, s => text with { Args = [Arg("numerals", string.Join('–', want)), Arg("key", s.Key?.Name() ?? "")] }, true)
        { Subjects = [new(SubjectKind.Progression, numerals)] };
    }

    /// <summary>A scale of a kind ("minor pentatonic") played for <paramref name="seconds"/> or more of the section.</summary>
    public static LinkQuery Scale(LessonBuilder b, string id, string kind, double seconds = 6)
    {
        var text = b.Shared("link.scale", "{scale}");
        ScaleUse? Best(SectionFacts s) => s.Scales.Where(x => x.Kind == kind && x.Seconds >= seconds).MaxBy(x => x.Seconds);
        return new LinkQuery(id, s => Best(s) is { } x ? Math.Min(1, x.Seconds / (3 * seconds)) : 0,
            s => text with { Args = [Arg("scale", Best(s)?.Name ?? kind)] })
        { Subjects = [new(SubjectKind.Scale, kind)] };
    }

    /// <summary>A section counted in <paramref name="beats"/> to the bar.</summary>
    public static LinkQuery Meter(LessonBuilder b, string id, int beats, string words)
    {
        var text = b.Shared("link." + id, words);
        return new LinkQuery(id, s => s.Meter == beats && s.Notes >= 8 ? 1 : 0, _ => text);
    }

    /// <summary>
    /// A section with a clear key, <paramref name="minor"/> or major: ranking puts the player's own songs first, so these
    /// are the keys they play in.
    /// </summary>
    public static LinkQuery Key(LessonBuilder b, bool minor)
    {
        var text = b.Shared("link.key", "in {key}");
        return new LinkQuery(minor ? "keyminor" : "keymajor", s => s.Key?.Minor == minor && s.Notes >= 16 ? 1 : 0,
            s => text with { Args = [Arg("key", s.Key?.Name() ?? "")] }, true);
    }

    /// <summary>A section in another key than the rest of the song.</summary>
    public static LinkQuery KeyChange(LessonBuilder b)
    {
        var text = b.Shared("link.keychange", "a key change to {key}");
        return new LinkQuery("keychange", s => s.KeyChange && s.Notes >= 8 ? 1 : 0, s => text with { Args = [Arg("key", s.Key?.Name() ?? "")] });
    }

    /// <summary>A part played with a capo.</summary>
    public static LinkQuery Capo(LessonBuilder b)
    {
        var text = b.Shared("link.capo", "a capo at fret {n}");
        return new LinkQuery("capo", s => s.Capo > 0 && s.Notes >= 8 ? 1 : 0, s => text with { Args = [Arg("n", s.Capo)] });
    }

    /// <summary>A part in a tuning other than standard (<paramref name="name"/>: one of <see cref="SongFacts.TuningName"/>'s, or null for any).</summary>
    public static LinkQuery Tuning(LessonBuilder b, string? name = null)
    {
        var text = b.Shared("link.tuning", "tuned {tuning}");
        return new LinkQuery("tuning" + name, s => s.Tuning.Length > 0 && s.Tuning != "other" && (name is null || s.Tuning == name) && s.Notes >= 8 ? 1 : 0,
            s => text with { Args = [Arg("tuning", s.Tuning)] });
    }

    /// <summary>An easy single-note riff: single notes only, slow, the hand in one place, low on the neck.</summary>
    public static LinkQuery EasyRiff(LessonBuilder b)
    {
        var text = b.Shared("link.easyriff", "an easy riff, frets {low}–{high}");
        return new("easyriff", s => s.SingleNotes >= 8 && s.Chords == 0 && s.NotesPerSecond is > 0 and <= 3 && s.HighFret <= 7 && s.HighFret - s.LowFret <= 4 && s.CountOf(SongFacts.Count.Bend) == 0
                ? 1 - s.NotesPerSecond / 6 : 0,
            s => text with { Args = [Arg("low", s.LowFret), Arg("high", s.HighFret)] });
    }
}
