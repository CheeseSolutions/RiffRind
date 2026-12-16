using RiffRind.Learn;
using RiffRind.Learn.Index;
using RiffRind.Music;

namespace RiffRind.AppCore;

/// <summary>One thing a section (or the whole part) asks of the player, with the lesson for it.</summary>
/// <param name="Words">What it is, as music writes it: the chords' names, the degrees, the scale; a technique's name
/// (<see cref="TechniqueCount.Name"/>) for the screen to word.</param>
/// <param name="Count">How often (techniques); 0: not counted.</param>
/// <param name="Lesson">The first lesson about it that isn't done yet, or the first one when all are; null: there is none.</param>
/// <param name="Done">Every lesson about it is done.</param>
/// <param name="Scale">The scale, to look it up.</param>
public sealed record SongAsk(SubjectKind Kind, string Words, int Count, Lesson? Lesson, bool Done, OutlineScale? Scale = null);

/// <summary>From a song to its lessons: what a section of it asks for, by the lessons' own links (<see cref="LessonsAbout"/>).</summary>
public static class SongLessons
{
    /// <summary>
    /// What <paramref name="section"/> asks for: its chord kinds that have a lesson (chords of one lesson together),
    /// the progressions that have one, its scales and its techniques.
    /// </summary>
    /// <param name="kind">The player's kind of instrument: only lessons that can be taken on it (null: none, the part is
    /// for another kind than the player's).</param>
    /// <param name="done">Whether the player has done a lesson, by its id.</param>
    /// <param name="missingFirst">What isn't learned yet comes first, then what has no lesson, then what is done; else in the order above.</param>
    public static IReadOnlyList<SongAsk> Of(OutlineSection section, InstrumentKind? kind, Func<string, bool> done, bool missingFirst = false)
    {
        SongAsk Ask(SubjectKind subject, string words, IReadOnlyList<Lesson> about, int count = 0, OutlineScale? scale = null)
        {
            var fit = about.Where(l => l.Ready && kind is { } k && l.Fits(k)).ToList();
            var next = fit.Find(l => !done(l.Id));
            return new SongAsk(subject, words, count, next ?? fit.FirstOrDefault(), fit.Count > 0 && next is null, scale);
        }

        var asks = new List<SongAsk>();
        var chords = section.Chords.Where(c => c.Symbol is not null)
            .Select(c => (c.Name, About: LessonsAbout.Of(new Subject(SubjectKind.Chord, c.Symbol!.Value.Quality.Suffix)))).Where(c => c.About.Count > 0);
        foreach (var group in chords.GroupBy(c => c.About[0].Id))
            asks.Add(Ask(SubjectKind.Chord, string.Join(" ", group.Select(c => c.Name)), group.First().About));
        foreach (var found in section.Numerals.Select(LessonsAbout.Progression).OfType<(string Degrees, IReadOnlyList<Lesson> Lessons)>().DistinctBy(p => p.Degrees))
            asks.Add(Ask(SubjectKind.Progression, found.Degrees, found.Lessons));
        // (A chord or progression without a lesson this player can take says nothing the chords themselves don't.)
        asks.RemoveAll(a => a.Lesson is null);
        foreach (var scale in section.Scales)
            asks.Add(Ask(SubjectKind.Scale, scale.Name, LessonsAbout.Of(new Subject(SubjectKind.Scale, scale.Kind)), scale: scale));
        foreach (var (name, count) in section.Techniques)
            asks.Add(Ask(SubjectKind.Technique, name, LessonsAbout.Of(new Subject(SubjectKind.Technique, name)), count));
        return missingFirst ? [.. asks.OrderBy(a => a.Done ? 2 : a.Lesson is null ? 1 : 0)] : asks;
    }
}
