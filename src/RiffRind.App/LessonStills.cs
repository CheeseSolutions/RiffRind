using System.Diagnostics.CodeAnalysis;
using RiffRind.App.Screens;
using RiffRind.Learn;

namespace RiffRind.App;

/// <summary>
/// Development: opens every lesson step that shows a figure (Read, Listen, Quiz) for a moment and saves a still of it,
/// <c>&lt;folder&gt;/&lt;lesson&gt;-&lt;step&gt;.ppm</c>, plus <c>stills.txt</c> (file, lesson, step title) for the catalog
/// (docs/learn.md §8). Steps that play are left out.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "The list is disposed when the last still is taken, which ends the run.")]
internal sealed class LessonStills
{
    /// <summary>Frames a step is drawn before its still: its figure settles, the screen's first-frame work is done.</summary>
    private const int Settle = 12;

    private readonly ShellContext _shell;
    private readonly string _folder;
    private readonly List<(Lesson Lesson, int Step, string Title)> _queue = [];
    private readonly StreamWriter _list;
    private int _at = -1, _frames;

    public LessonStills(ShellContext shell, string spec)
    {
        _shell = shell;
        Views.ViewStills.RingPhase = 0.5f; // a still is the same every time
        var parts = spec.Split(';');
        _folder = parts[0];
        var prefix = parts.Length > 1 ? parts[1] : "";
        Directory.CreateDirectory(_folder);
        _list = new StreamWriter(Path.Combine(_folder, "stills.txt"));
        var context = AppCore.Lessons.ContextOf(shell.App.Settings, 0);
        foreach (var lesson in Curriculum.All)
        {
            if (!lesson.Ready || !lesson.Id.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var steps = lesson.Build(context).Steps;
            for (var i = 0; i < steps.Count; i++)
            {
                if (steps[i] is ReadStep { Figure: not null } or ListenStep or QuizStep)
                    _queue.Add((lesson, i, steps[i].Title.Fill(shell.T(steps[i].Title.Key))));
            }
        }
    }

    public bool Done { get; private set; }

    /// <summary>After each frame: the file to save it to when a step has settled; moves on to the next step.</summary>
    public string? Next()
    {
        if (Done) return null;
        if (_at >= 0 && ++_frames == Settle)
        {
            var (lesson, step, title) = _queue[_at];
            var file = $"{lesson.Id}-{step + 1:00}.ppm";
            _list.WriteLine($"{file}\t{lesson.Id}\t{title}");
            return Path.Combine(_folder, file);
        }
        if (_at >= 0 && _frames <= Settle) return null;
        if (_at >= 0) _shell.Screens.Pop();
        if (++_at >= _queue.Count)
        {
            _list.Dispose();
            Done = true;
            return null;
        }
        _frames = 0;
        _shell.Screens.Push(new LessonScreen(_shell, _queue[_at].Lesson, 0, _queue[_at].Step, quizSeed: 1));
        return null;
    }
}
