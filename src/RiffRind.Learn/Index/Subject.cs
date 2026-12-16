namespace RiffRind.Learn.Index;

public enum SubjectKind
{
    /// <summary>A technique's name or one of <see cref="SongFacts.Count"/>.</summary>
    Technique,
    /// <summary>A kind of chord by its suffix ("5", "sus4").</summary>
    Chord,
    /// <summary>A kind of scale by its name ("minor pentatonic").</summary>
    Scale,
    /// <summary>Degrees that follow each other ("I IV V").</summary>
    Progression,
}

/// <summary>
/// What a lesson is about, as it is found in a chart. A <see cref="LinkQuery"/> goes from the lesson to the songs and
/// asks for a good example of it (plenty, and plain); <see cref="LessonsAbout"/> goes from a song to the lessons, where
/// one palm mute is reason enough to learn palm muting.
/// </summary>
public readonly record struct Subject(SubjectKind Kind, string Name);

/// <summary>The lessons about a <see cref="Subject"/>: the links of every lesson (<c>Lessons.Links</c>) read the other way round.</summary>
public static class LessonsAbout
{
    private static readonly Lazy<Dictionary<Subject, List<Lesson>>> BySubject = new(Collect);
    /// <summary>The progressions that have a lesson, the longest first.</summary>
    private static readonly Lazy<string[][]> Progressions = new(() =>
        [.. BySubject.Value.Keys.Where(s => s.Kind == SubjectKind.Progression).Select(s => Split(s.Name)).OrderByDescending(d => d.Length)]);

    /// <summary>
    /// The lessons about <paramref name="subject"/>: the ones about little else first ("Suspended chords" before
    /// "Sixths, add9 and sus"), in the order of the path among equals; empty when there is none.
    /// </summary>
    public static IReadOnlyList<Lesson> Of(Subject subject) => BySubject.Value.GetValueOrDefault(subject) ?? [];

    /// <summary>
    /// The longest progression with a lesson that <paramref name="numerals"/> (a section's degrees in order, "i VI VII i")
    /// contains, and its lessons (<see cref="Of"/>); null when none is in it. Power chords count as the
    /// degrees they stand for: a riff on E5 C5 D5 is still i VI VII.
    /// </summary>
    public static (string Degrees, IReadOnlyList<Lesson> Lessons)? Progression(string numerals)
    {
        string[] played = [.. Split(numerals).Select(n => n.Length > 1 && n[^1] == '5' ? n[..^1] : n)];
        if (Progressions.Value.FirstOrDefault(p => Times(played, p) > 0) is not { } found) return null;
        var degrees = string.Join(' ', found);
        return (degrees, Of(new Subject(SubjectKind.Progression, degrees)));
    }

    /// <summary>How often <paramref name="wanted"/> comes in <paramref name="played"/>, in a row.</summary>
    internal static int Times(string[] played, string[] wanted)
    {
        var times = 0;
        for (var i = 0; i + wanted.Length <= played.Length; i++)
            if (played.AsSpan(i, wanted.Length).SequenceEqual(wanted)) times++;
        return times;
    }

    internal static string[] Split(string numerals) => numerals.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static Dictionary<Subject, List<Lesson>> Collect()
    {
        var about = new List<(Lesson Lesson, Subject[] Subjects)>();
        foreach (var lesson in Curriculum.InPathOrder())
        {
            // (What a lesson looks for is the same for every instrument it can be taken on.)
            if (lesson.Links?.Invoke(new LessonBuilder(lesson.Id, Guitar.GuitarContext.Standard)) is not { } links) continue;
            about.Add((lesson, [.. links.Queries.SelectMany(q => q.Subjects).Distinct()]));
        }
        // (OrderBy keeps the path's order among equals.)
        return about.OrderBy(a => a.Subjects.Length).SelectMany(a => a.Subjects.Select(s => (Subject: s, a.Lesson)))
            .GroupBy(x => x.Subject).ToDictionary(g => g.Key, g => g.Select(x => x.Lesson).ToList());
    }
}
