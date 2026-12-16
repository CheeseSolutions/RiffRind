using RiffRind.Learn;
using RiffRind.Songs.Guitar;

namespace RiffRind.AppCore;

/// <summary>How a try went: hits of the notes judged, whether that passes the step, and in time how the notes sat on the beat.</summary>
public sealed record TryOutcome(bool Judged, int Hits, int Notes, bool Passed, bool Wait, (double Mean, double Spread)? Timing)
{
    public double Score => Notes == 0 ? 0 : (double)Hits / Notes;
}

/// <summary>How a quiz went.</summary>
public sealed record QuizOutcome(int Right, int Count, double Score, bool Passed);

/// <summary>Practice opened from a lesson's song link: on a section, at a speed, with the lesson's views.</summary>
public sealed record PracticeStart(int Section, float Speed = Practice.MaxSpeed, LessonView? View = null);

/// <summary>
/// A lesson being taken (docs/learn.md §1), without a screen: built for the player's instrument, the step it is on,
/// the step's run (a watch or a try, <see cref="LessonRun"/>) or quiz (<see cref="QuizRun"/>), whether the step was
/// passed, and the player's progress, kept as they go (the step reached, scores, done). <c>LessonScreen</c> draws it.
/// </summary>
public sealed class LessonSession : IDisposable
{
    private readonly AppHost _app;
    private readonly int? _quizSeed;

    /// <param name="step">The step to open on (from 0); −1: where the player left it.</param>
    /// <param name="quizSeed">The quizzes' questions from this seed (the lesson stills); null: different every time.</param>
    public LessonSession(AppHost app, Lesson lesson, int player, int step = -1, int? quizSeed = null)
    {
        _app = app;
        _quizSeed = quizSeed;
        Lesson = lesson;
        Player = player;
        Context = Lessons.ContextOf(app.Settings, player) with { Misses = app.Progress.Misses(ProfileId) };
        Plan = lesson.Build(Context);
        // Back where the player left it, unless it was finished.
        var progress = app.Progress.Lesson(ProfileId, Context.Kind, lesson.Id);
        GoTo(step >= 0 ? step : progress is { Done: false } p ? Math.Clamp(p.Step, 0, Plan.Steps.Count - 1) : 0);
    }

    public Lesson Lesson { get; }
    public LessonPlan Plan { get; }
    public LessonContext Context { get; }
    public int Player { get; }
    /// <summary>The seat whose tone the lesson's sounds play through (the player's, or the last seat's when there are fewer).</summary>
    public int Seat => _app.Settings.Roster.ToneSeatOf(Player);
    public int Index { get; private set; } = -1;
    public Step Current => Plan.Steps[Index];
    public bool First => Index == 0;
    public bool Last => Index == Plan.Steps.Count - 1;
    public LessonRun? Run { get; private set; }
    public QuizRun? Quiz { get; private set; }
    /// <summary>The step's try or quiz passed at least once since the step was opened.</summary>
    public bool Passed { get; private set; }
    /// <summary>The last try's or quiz's outcome on this step (null: none yet).</summary>
    public TryOutcome? LastTry { get; private set; }
    public QuizOutcome? LastQuiz { get; private set; }
    /// <summary>A watch or a try is playing (the guitar plays the lesson, it presses no buttons).</summary>
    public bool Running => Run is { Listening: true } or { Trying: true };

    private string ProfileId => _app.Settings.Roster.ProfileOf(Player).Id;

    private double Pass => Current switch { TryStep t => t.Pass, QuizStep q => q.Pass, _ => Learn.Step.DefaultPass };

    /// <summary>Opens step <paramref name="step"/>: its run starts (a watch plays at once), the step reached is kept.</summary>
    public void GoTo(int step)
    {
        StopAll();
        Passed = false;
        LastTry = null;
        LastQuiz = null;
        Index = Math.Clamp(step, 0, Plan.Steps.Count - 1);
        Record(null, false);
        switch (Current)
        {
            case WatchStep watch:
                Run = new LessonRun(_app, watch.Exercise.Song, Seat, watch.Exercise.Backing);
                Run.Listen();
                break;
            case TryStep tried:
                // (A try is judged on the player's own input.)
                Run = new LessonRun(_app, tried.Exercise.Song, Player, tried.Exercise.Backing);
                break;
            case QuizStep:
                NewQuiz();
                break;
        }
    }

    /// <summary>The quiz asked again from the start.</summary>
    public void RestartQuiz()
    {
        if (Current is not QuizStep) return;
        Quiz?.Dispose();
        LastQuiz = null;
        NewQuiz();
    }

    private void NewQuiz()
    {
        var step = (QuizStep)Current;
        Quiz = new QuizRun(_app, step.Quiz, Player, _quizSeed ?? Environment.TickCount, step.Title.Key);
    }

    /// <summary>Per frame: the run goes on; a try that ended is judged and kept, a quiz that ended is scored and kept.</summary>
    public void Update(double dt)
    {
        Run?.Update();
        if (Run is { Finished: true } finished) Ended(finished);
        if (Quiz is { } quiz)
        {
            var done = quiz.State == QuizState.Done;
            quiz.Update(dt);
            if (!done && quiz.State == QuizState.Done) QuizEnded(quiz);
        }
    }

    private void Ended(LessonRun run)
    {
        var trying = run.Trying;
        run.Stop();
        if (!trying || run.LastTry is not { } t) return;
        if (!t.Judged || t.Notes == 0)
        {
            LastTry = new TryOutcome(false, t.Hits, t.Notes, false, t.Wait, null);
            return;
        }
        var outcome = new TryOutcome(true, t.Hits, t.Notes, (double)t.Hits / t.Notes >= Pass, t.Wait, t.Wait ? null : run.LastTiming);
        LastTry = outcome;
        Passed |= outcome.Passed;
        Record(outcome.Score, false);
    }

    private void QuizEnded(QuizRun quiz)
    {
        LastQuiz = new QuizOutcome(quiz.Right, quiz.Count, quiz.Score, quiz.Score >= Pass);
        Passed |= LastQuiz.Passed;
        Record(quiz.Score, false);
        _app.Progress.RecordQuiz(ProfileId, quiz.Tally);
    }

    /// <summary>A figure's or an example's sound through the seat's tone; false when the audio is off.</summary>
    public bool Play(Songs.Song sound) => _app.Audition.Play(sound.Parts[0], 0, sound.Length, Seat);

    /// <summary>
    /// A song link opened for practice: on its section, with the step's views, slowed down when it is quick or when
    /// the notes are hidden (by ear, as a player transcribing would). The step is kept, so the lesson opens here again.
    /// Returns the practice and the part per seat (the player's on the link's).
    /// </summary>
    public (PracticeStart Start, string?[] Parts) Practice(SongLink link)
    {
        var seats = Math.Max(1, _app.Settings.Roster.Seats.Count);
        var parts = new string?[seats];
        parts[Math.Min(Player, seats - 1)] = link.Part;
        var view = Current is CheckOutStep step ? step.View : new LessonView();
        var speed = view.HideNotes == true ? 70 : link.Section.NotesPerSecond > 5 ? 80 : 100;
        Record(null, false);
        return (new PracticeStart(link.Section.Index, speed, view), parts);
    }

    /// <summary>The lesson is done.</summary>
    public void Finish() => Record(null, true);

    private void Record(double? score, bool done) => _app.Progress.RecordLesson(ProfileId, Context.Kind, Lesson.Id, Index, score, done, DateTime.Now);

    private void StopAll()
    {
        Run?.Dispose();
        Run = null;
        Quiz?.Dispose();
        Quiz = null;
        _app.Audition.Stop();
    }

    public void Dispose() => StopAll();
}
