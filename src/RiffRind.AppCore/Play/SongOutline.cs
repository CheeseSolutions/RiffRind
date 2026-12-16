using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Learn.Index;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.AppCore;

/// <summary>What a section is mostly about: what a list says of it in one line.</summary>
public enum SectionSubject
{
    /// <summary>Nothing is played in it.</summary>
    Rest,
    Chords, Scale, Technique,
    /// <summary>Notes without a chord, a scale or a technique to name.</summary>
    Notes,
}

/// <summary>A chord of a section: its name, the chord it is (null: the chart's own word for something else), and the
/// shape the song plays it with (null: not a guitar's).</summary>
public sealed record OutlineChord(string Name, ChordSymbol? Symbol, ChordShape? Shape);

/// <summary>A scale of a section: its name as the key spells it, its root (a pitch class) and kind.</summary>
public sealed record OutlineScale(string Name, int Root, string Kind);

/// <summary>How often something is played in a section: a <see cref="Technique"/>'s name or one of <see cref="SongFacts.Count"/>.</summary>
public readonly record struct TechniqueCount(string Name, int Count);

/// <summary>One section of a part as the song page shows it.</summary>
/// <param name="Index">Into <see cref="Song.SectionsOf"/>: what practice opens.</param>
/// <param name="Name">The section's name, numbered when the part has several of it ("Verse 2").</param>
/// <param name="Attacks">Notes and chords struck, a chord once.</param>
/// <param name="Chords">The chords in the order they come, each once.</param>
/// <param name="Progression">As <see cref="ChartTheory.Progressions"/>.</param>
/// <param name="Numerals">The chords' degrees in the order they come, changes only ("i VI VII i"); one per section, so several for the whole part.</param>
/// <param name="Scales">The scales of its single-note passages, the longest played first.</param>
/// <param name="Techniques">What it asks of the hands, the most frequent first (empty for a part that isn't a guitar's).</param>
public sealed record OutlineSection(int Index, Section Section, string Name, int Attacks, MusicalKey? Key,
    IReadOnlyList<OutlineChord> Chords, string Progression, IReadOnlyList<string> Numerals, IReadOnlyList<OutlineScale> Scales, IReadOnlyList<TechniqueCount> Techniques, SectionSubject Subject)
{
    public double Seconds => Section.End - Section.Start;
    public double AttacksPerSecond => Seconds > 0 ? Attacks / Seconds : 0;
    public bool IsPlayed => Attacks > 0;
}

/// <summary>
/// A part section by section: chords, scales, key and techniques, for the song page. Made from the part's theory
/// (<see cref="ChartTheory"/>) and, for a guitar, the facts lessons find songs with (<see cref="SongFacts"/>).
/// </summary>
public sealed class SongOutline
{
    /// <summary>What is worth saying of a section, of all that <see cref="SongFacts"/> counts: things a player does on
    /// purpose, not where the beat falls or which way the pick goes.</summary>
    internal static readonly string[] Told =
    [
        .. SectionFacts.Extras, nameof(Technique.Accent), nameof(Technique.LetRing),
        SongFacts.Count.Barre, SongFacts.Count.Arpeggio, SongFacts.Count.Octave, SongFacts.Count.Gallop,
    ];

    public required Part Part { get; init; }
    public MusicalKey? Key { get; init; }
    public required IReadOnlyList<OutlineSection> Sections { get; init; }
    /// <summary>The part as if it were one section: everything it asks for (<see cref="OutlineSection.Index"/> is −1, it has no name).</summary>
    public required OutlineSection Whole { get; init; }

    public static SongOutline Of(Song song, Part part)
    {
        var guitar = part as GuitarPart;
        var theory = guitar is null ? new ChartTheory(song, part) : new GuitarTheory(song, guitar);
        var facts = guitar is null ? null : SongFacts.OfPart(song, guitar, (GuitarTheory)theory);
        var sections = song.SectionsOf(part);
        var names = Numbered([.. sections.Select(s => s.Name)]);
        var times = part.NoteTimes.ToArray();
        var chords = part.PitchChords();
        var made = new OutlineSection[sections.Count];
        for (var i = 0; i < made.Length; i++)
        {
            var section = sections[i];
            bool Inside(double time) => time >= section.Start && time < section.End;
            var counted = facts?.Sections.Find(f => f.Index == i);
            var held = new List<OutlineChord>();
            var degrees = new List<string>();
            var struck = 0;
            for (var c = 0; c < chords.Length; c++)
            {
                if (!Inside(chords[c].Time)) continue;
                struck++;
                var name = theory.ChordNames[c];
                var degree = theory.ChordNumerals[c];
                if (degree.Length > 0 && (degrees.Count == 0 || degrees[^1] != degree)) degrees.Add(degree);
                if (name.Length == 0 || held.Exists(h => h.Name == name)) continue;
                var shape = guitar is not null && guitar.Chords[c].Shape is var s && s >= 0 && s < guitar.Shapes.Count ? guitar.Shapes[s] : null;
                held.Add(new OutlineChord(name, theory.Chords[c], shape));
            }
            var attacks = Attacks(times, section);
            var scales = Scales(theory.Phrases.Where(p => p.End > section.Start && p.Start < section.End));
            TechniqueCount[] techniques = counted is null ? []
                : [.. Told.Select(t => new TechniqueCount(t, counted.CountOf(t))).Where(t => t.Count > 0).OrderByDescending(t => t.Count)];
            made[i] = new OutlineSection(i, section, names[i], attacks, theory.SectionKeys[i], held, theory.Progressions[i], degrees.Count > 1 ? [string.Join(' ', degrees)] : [], scales, techniques,
                About(attacks, held.Count > 0 ? struck : 0, scales.Length, techniques.Length));
        }
        var all = made.SelectMany(s => s.Techniques).GroupBy(t => t.Name).Select(g => new TechniqueCount(g.Key, g.Sum(t => t.Count)));
        var whole = new OutlineSection(-1, new Section("", 0, song.Length), "", made.Sum(s => s.Attacks), theory.Key,
            [.. made.SelectMany(s => s.Chords).DistinctBy(c => c.Name)], "", [.. made.SelectMany(s => s.Numerals).Distinct()],
            Scales(theory.Phrases), [.. all.OrderByDescending(t => t.Count)], SectionSubject.Notes);
        return new SongOutline { Part = part, Key = theory.Key, Sections = made, Whole = whole };
    }

    /// <summary>The passages' scales, each once, the longest played first.</summary>
    private static OutlineScale[] Scales(IEnumerable<ScalePhrase> phrases) =>
        [.. phrases.Where(p => p.Name.Length > 0).GroupBy(p => p.Name).OrderByDescending(g => g.Sum(p => p.End - p.Start))
            .Select(g => new OutlineScale(g.Key, g.First().Root, g.First().Scale.Name))];

    /// <summary>Chords when they are half of what is struck, else the scale, a technique, or chords after all.</summary>
    private static SectionSubject About(int attacks, int chords, int scales, int techniques) =>
        attacks == 0 ? SectionSubject.Rest
        : chords * 2 >= attacks ? SectionSubject.Chords
        : scales > 0 ? SectionSubject.Scale
        : chords > 0 ? SectionSubject.Chords
        : techniques > 0 ? SectionSubject.Technique
        : SectionSubject.Notes;

    /// <summary>How often something is struck in <paramref name="section"/>: notes struck together once.</summary>
    private static int Attacks(double[] times, Section section)
    {
        var count = 0;
        var last = double.NegativeInfinity;
        foreach (var time in times)
        {
            if (time < section.Start || time >= section.End) continue;
            if (!Part.StruckTogether(last, time)) count++;
            last = time;
        }
        return count;
    }

    /// <summary>Names that come more than once get their number in the order they come; the others stay as they are.</summary>
    public static string[] Numbered(IReadOnlyList<string> names)
    {
        var all = names.GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
        var seen = new Dictionary<string, int>();
        var made = new string[names.Count];
        for (var i = 0; i < made.Length; i++)
        {
            var n = seen[names[i]] = seen.GetValueOrDefault(names[i]) + 1;
            made[i] = all[names[i]] > 1 ? $"{names[i]} {n}".TrimStart() : names[i];
        }
        return made;
    }
}
