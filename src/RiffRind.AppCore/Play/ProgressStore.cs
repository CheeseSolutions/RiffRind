using RiffRind.Music;
using RiffRind.Play;
using System.Text.Json;
using System.Text.Json.Serialization;
using RiffRind.Songs;

namespace RiffRind.AppCore;

/// <summary>How a profile has done on one part of a song. Accuracies are 0 to 1.</summary>
public sealed record PartProgress
{
    /// <summary>Times the part was played through (most of its notes judged).</summary>
    public int Plays { get; set; }
    public double Best { get; set; }
    public double Last { get; set; }
    public DateTime LastPlayed { get; set; }
    /// <summary>Per section of the song (by name and start, see <see cref="ProgressStore.SectionKey"/>): the best and the latest accuracy.</summary>
    public Dictionary<string, SectionProgress> Sections { get; set; } = new();
}

public sealed record SectionProgress(double Best, double Last, int Rounds);

/// <summary>
/// How far a profile got with one lesson (docs/learn.md §8): the step it reached, its exercise scores (0 to 1, −1 when
/// it hasn't played one yet) and whether it finished it.
/// </summary>
public sealed record LessonProgress
{
    /// <summary>The furthest step reached (0: the first).</summary>
    public int Step { get; set; }
    public double Best { get; set; } = -1;
    public double Last { get; set; } = -1;
    /// <summary>Every step was gone through to the end.</summary>
    public bool Done { get; set; }
    public DateTime LastDone { get; set; }
}

/// <summary>Everything a profile has played: song and part (<see cref="PartKey.Of(Songs.Library.LibraryEntry, Track)"/>) → progress.</summary>
public sealed record ProfileProgress
{
    public Dictionary<string, PartProgress> Parts { get; set; } = new();
    /// <summary>Per kind of instrument and lesson (<see cref="ProgressStore.LessonKey"/>): a lesson done on a guitar isn't done on another instrument.</summary>
    public Dictionary<string, LessonProgress> Lessons { get; set; } = new();
    /// <summary>Per kind of quiz question (<c>RiffRind.Learn.Question.Kind</c>): how many were asked and answered right the first time.</summary>
    public Dictionary<string, QuizTally> Quizzes { get; set; } = new();
}

/// <summary>Quiz questions of one kind: asked, and answered right the first time.</summary>
public sealed record QuizTally(int Asked, int Right)
{
    public double Missed => Asked == 0 ? 0 : 1 - (double)Right / Asked;
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ProfileProgress))]
internal sealed partial class ProgressJson : JsonSerializerContext;

/// <summary>
/// What each profile has learned (docs/flows.md): per song part how often it was played and how well, and the same
/// per section, so weak spots can be found. One file per profile in <see cref="AppPaths.ProgressDirectory"/>,
/// written when something is recorded. One thread (the UI's).
/// </summary>
public sealed class ProgressStore(AppPaths paths)
{
    /// <summary>Fewer judged notes than this say nothing about a section or a part.</summary>
    public const int MinNotes = 4;
    /// <summary>A part counts as played through when this share of its notes was judged.</summary>
    public const double PlayedShare = 0.5;

    private readonly Dictionary<string, ProfileProgress> _loaded = [];

    /// <summary>Counts up whenever something is recorded.</summary>
    public int Version { get; private set; }
    /// <summary>Why the last read or write failed, or null.</summary>
    public Problem? Problem { get; private set; }

    public static string SectionKey(Section section) => $"{section.Name}@{section.Start:0.0}";

    public ProfileProgress Of(string profileId)
    {
        if (_loaded.TryGetValue(profileId, out var known)) return known;
        ProfileProgress? read = null;
        try
        {
            var file = paths.ProgressFile(profileId);
            if (File.Exists(file)) read = JsonSerializer.Deserialize(File.ReadAllText(file), ProgressJson.Default.ProfileProgress);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { Problem = new Problem(ProblemKind.ProgressUnreadable, e.Message, paths.ProgressFile(profileId)); }
        read ??= new ProfileProgress();
        read.Parts ??= new();
        read.Lessons ??= new();
        // (Lessons were kept by their id alone while there were only guitars: those are the guitar's.)
        foreach (var id in read.Lessons.Keys.Where(k => !k.Contains('/')).ToList())
            if (read.Lessons.Remove(id, out var had)) read.Lessons.TryAdd(LessonKey(InstrumentKind.Guitar, id), had);
        return _loaded[profileId] = read;
    }

    /// <summary>
    /// Forgets everything a profile has played and learnt, and deletes its file: the profile was deleted (its id
    /// goes to the next new profile, which starts with nothing).
    /// </summary>
    public void Forget(string profileId)
    {
        _loaded.Remove(profileId);
        Version++;
        try { File.Delete(paths.ProgressFile(profileId)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = new Problem(ProblemKind.ProgressUnreadable, e.Message, paths.ProgressFile(profileId)); }
    }

    public PartProgress? Of(string profileId, string partKey) => Of(profileId).Parts.GetValueOrDefault(partKey);

    /// <summary>
    /// Records what was just played of a part: every section with enough judged notes, and the part as a whole when
    /// most of it was played. Returns whether anything was recorded.
    /// </summary>
    public bool Record(string profileId, string partKey, Song song, NoteResults results, DateTime now)
    {
        var chart = results.Chart;
        var notes = chart.Sounds;
        var state = results.State;
        int judged = 0, hits = 0;
        var sections = song.SectionsOf(chart.Part);
        Span<int> sectionJudged = sections.Count <= 256 ? stackalloc int[sections.Count] : new int[sections.Count];
        Span<int> sectionHits = sections.Count <= 256 ? stackalloc int[sections.Count] : new int[sections.Count];
        sectionJudged.Clear();
        sectionHits.Clear();
        var at = 0;
        for (var i = 0; i < notes.Length; i++)
        {
            if (state[i] == NoteState.Pending) continue;
            judged++;
            var hit = state[i] == NoteState.Hit;
            if (hit) hits++;
            while (at < sections.Count - 1 && notes[i].Time >= sections[at].End) at++;
            if (at < sections.Count && notes[i].Time >= sections[at].Start && notes[i].Time < sections[at].End)
            {
                sectionJudged[at]++;
                if (hit) sectionHits[at]++;
            }
        }
        if (judged < MinNotes) return false;

        var all = Of(profileId);
        var part = all.Parts.GetValueOrDefault(partKey) ?? new PartProgress();
        var recorded = false;
        for (var s = 0; s < sections.Count; s++)
        {
            if (sectionJudged[s] < MinNotes) continue;
            var accuracy = (double)sectionHits[s] / sectionJudged[s];
            var key = SectionKey(sections[s]);
            var before = part.Sections.GetValueOrDefault(key);
            part.Sections[key] = new SectionProgress(Math.Max(before?.Best ?? 0, accuracy), accuracy, (before?.Rounds ?? 0) + 1);
            recorded = true;
        }
        if (judged >= notes.Length * PlayedShare)
        {
            var accuracy = (double)hits / judged;
            part.Plays++;
            part.Last = accuracy;
            part.Best = Math.Max(part.Best, accuracy);
            recorded = true;
        }
        if (!recorded) return false;
        part.LastPlayed = now;
        all.Parts[partKey] = part;
        Version++;
        Save(profileId, all);
        return true;
    }

    /// <summary>What <paramref name="profileId"/> did of lesson <paramref name="lessonId"/> on a <paramref name="kind"/> of instrument, or null when it never opened it.</summary>
    public LessonProgress? Lesson(string profileId, InstrumentKind kind, string lessonId) => Of(profileId).Lessons.GetValueOrDefault(LessonKey(kind, lessonId));

    /// <summary>The key of a lesson's progress: "guitar/T1.1".</summary>
    public static string LessonKey(InstrumentKind kind, string lessonId) => $"{kind.ToString().ToLowerInvariant()}/{lessonId}";

    /// <summary>
    /// Records a lesson's progress: the step reached (kept when an earlier one is opened again), an exercise score when
    /// one was just played (null: none), and that the lesson was finished.
    /// </summary>
    public void RecordLesson(string profileId, InstrumentKind kind, string lessonId, int step, double? score, bool done, DateTime now)
    {
        var all = Of(profileId);
        lessonId = LessonKey(kind, lessonId);
        var before = all.Lessons.GetValueOrDefault(lessonId);
        var next = (before ?? new LessonProgress()) with { };
        next.Step = Math.Max(next.Step, step);
        if (score is { } s)
        {
            next.Last = s;
            next.Best = Math.Max(next.Best, s);
        }
        if (done)
        {
            next.Done = true;
            next.LastDone = now;
        }
        if (before is not null && before == next) return;
        all.Lessons[lessonId] = next;
        Version++;
        Save(profileId, all);
    }

    /// <summary>Adds a quiz's results per kind of question (<see cref="QuizRun.Tally"/>).</summary>
    public void RecordQuiz(string profileId, IReadOnlyDictionary<string, (int Asked, int Right)> tally)
    {
        if (tally.Count == 0) return;
        var all = Of(profileId);
        foreach (var (kind, (asked, right)) in tally)
        {
            var before = all.Quizzes.GetValueOrDefault(kind) ?? new QuizTally(0, 0);
            all.Quizzes[kind] = new QuizTally(before.Asked + asked, before.Right + right);
        }
        Version++;
        Save(profileId, all);
    }

    /// <summary>How often <paramref name="profileId"/> missed each kind of quiz question (for a lesson's <c>LessonContext.Misses</c>).</summary>
    public IReadOnlyDictionary<string, double> Misses(string profileId) => Of(profileId).Quizzes.Where(x => x.Value.Asked > 0).ToDictionary(x => x.Key, x => x.Value.Missed);

    private void Save(string profileId, ProfileProgress progress)
    {
        try
        {
            var file = paths.ProgressFile(profileId);
            Songs.SafeFile.Write(file, JsonSerializer.Serialize(progress, ProgressJson.Default.ProfileProgress));
            Problem = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = new Problem(ProblemKind.ProgressNotSaved, e.Message); }
    }
}
