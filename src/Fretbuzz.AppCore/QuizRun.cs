using Fretbuzz.Learn;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

public enum QuizState { Asking, Right, Wrong, Done }

/// <summary>
/// A lesson's quiz being answered (docs/learn.md §1): the questions one by one, answered by playing a note or a chord
/// on the seat's instrument, or by choosing. A question counts when it was right the first time; a note or chord
/// played wrong shows what was heard and where the answer is, and the question stays until it is played. Ear
/// questions play their sound by themselves. UI thread.
/// </summary>
public sealed class QuizRun : IDisposable
{
    /// <summary>How long a right answer stays before the next question.</summary>
    public const double RightPause = 1.0;

    private readonly AppHost _app;
    private readonly Quiz _quiz;
    private readonly int _seat;
    private readonly Random _random;
    private readonly NoteListener _notes;
    private readonly ChordListener _chords;
    private double _since;
    private bool _armed, _played;
    private int? _judgedNote;
    private string _judgedChord = "";

    private readonly string _kind;
    private readonly Dictionary<string, (int Asked, int Right)> _tally = [];

    /// <param name="kind">The kind of its questions when they don't say (<see cref="Question.Kind"/>): the quiz step's title key.</param>
    public QuizRun(AppHost app, Quiz quiz, int seat, int seed, string kind = "")
    {
        _app = app;
        _quiz = quiz;
        _kind = kind;
        _seat = seat;
        _random = new Random(seed);
        _notes = new NoteListener(app.Engine, app.Settings, seat);
        _chords = new ChordListener(app.Engine, app.Settings, seat);
        Current = quiz.Ask(_random, 0);
    }

    public int Index { get; private set; }
    public int Count => _quiz.Count;
    /// <summary>Questions right the first time.</summary>
    public int Right { get; private set; }
    public Question Current { get; private set; }
    public QuizState State { get; private set; }
    /// <summary>The current question was answered wrong once (it no longer counts).</summary>
    public bool Missed { get; private set; }
    /// <summary>The option chosen last (a choice question), or −1.</summary>
    public int Chosen { get; private set; } = -1;
    /// <summary>The note or chord heard last for a played answer (MIDI note, or a chord), for showing it.</summary>
    public int? HeardNote { get; private set; }
    public ChordSymbol? HeardChord { get; private set; }
    /// <summary>The answer must be played and the seat can be heard.</summary>
    public bool Listening => Current.Answer is PlayChord ? _app.Engine.IsRunning && _seat < _app.Settings.Seats.Count : _notes.Listening;
    public double Score => Count == 0 ? 0 : (double)Right / Count;

    /// <summary>Plays the question's sound through the seat's tone.</summary>
    public void Hear()
    {
        if (Current.Sound is { } sound) _app.Audition.Play(sound.Tracks[0], 0, sound.Length, Math.Min(_seat, Math.Max(0, _app.Settings.Seats.Count - 1)));
    }

    /// <summary>Every frame; <paramref name="dt"/>: seconds since the last.</summary>
    public void Update(double dt)
    {
        if (State == QuizState.Done) return;
        _since += dt;
        if (Current.Ear && !_played && _since > 0.4)
        {
            _played = true;
            Hear();
        }
        if (State == QuizState.Right)
        {
            if (_since >= RightPause) Next();
            return;
        }
        switch (Current.Answer)
        {
            case PlayNote want:
                _notes.Update(dt);
                // A note still ringing from the last answer doesn't answer this one: wait for quiet or another note.
                if (!_armed) _armed = _notes.Silent || (_notes.Note is { } still && still != _judgedNote);
                if (!_armed || _notes.Note is not { } note) break;
                HeardNote = note;
                _judgedNote = note;
                _armed = false;
                if (want.AnyOctave ? (note - want.Pitch) % 12 == 0 : note == want.Pitch) Answered(true);
                else Missed = true;
                break;
            case PlayChord chord:
                _chords.Update();
                var name = _chords.Chord;
                if (!_armed) _armed = name.Length == 0 || name != _judgedChord;
                if (!_armed || _chords.Heard is not { } heard) break;
                HeardChord = heard;
                _judgedChord = name;
                _armed = false;
                if (heard.Root % 12 == chord.Chord.Root % 12 && heard.Quality.Suffix == chord.Chord.Quality.Suffix) Answered(true);
                else Missed = true;
                break;
        }
    }

    /// <summary>Answers a choice question with option <paramref name="option"/>.</summary>
    public void Choose(int option)
    {
        if (State != QuizState.Asking || Current.Answer is not Choose choose) return;
        Chosen = option;
        if (option == choose.Correct) Answered(true);
        else
        {
            Missed = true;
            State = QuizState.Wrong;
        }
    }

    /// <summary>Shows the answer of a question to play: it no longer counts, and the next one comes after it is seen.</summary>
    public void Reveal()
    {
        if (State != QuizState.Asking) return;
        Missed = true;
        State = QuizState.Wrong;
    }

    /// <summary>Per kind of question: how many were answered and how many right the first time (<see cref="Question.Kind"/>).</summary>
    public IReadOnlyDictionary<string, (int Asked, int Right)> Tally => _tally;

    private void CountAnswer(bool right)
    {
        var kind = Current.Kind ?? _kind;
        if (kind.Length == 0) return;
        var (asked, got) = _tally.GetValueOrDefault(kind);
        _tally[kind] = (asked + 1, got + (right ? 1 : 0));
    }

    private void Answered(bool right)
    {
        CountAnswer(right && !Missed);
        if (right && !Missed) Right++;
        State = QuizState.Right;
        _since = 0;
    }

    /// <summary>On to the next question (or the end).</summary>
    public void Next()
    {
        _app.Audition.Stop();
        // A question left wrong (or revealed) counts as missed.
        if (State == QuizState.Wrong) CountAnswer(false);
        Index++;
        if (Index >= Count)
        {
            State = QuizState.Done;
            return;
        }
        Current = _quiz.Ask(_random, Index);
        State = QuizState.Asking;
        Missed = false;
        Chosen = -1;
        HeardNote = null;
        HeardChord = null;
        _since = 0;
        _played = false;
    }

    public void Dispose()
    {
        _app.Audition.Stop();
        _notes.Dispose();
        _chords.Dispose();
    }
}
