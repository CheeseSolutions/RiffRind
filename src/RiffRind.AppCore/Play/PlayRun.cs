using RiffRind.Audio.Engine;
using RiffRind.Learn;
using RiffRind.Play;
using RiffRind.Songs;

namespace RiffRind.AppCore;

/// <summary>What happened in a frame of a <see cref="PlayRun"/>, for the screen to word.</summary>
/// <param name="FasterTo">Practice made the next round faster: the new speed in percent.</param>
/// <param name="Ended">The song played to its end.</param>
public readonly record struct PlayFrame(float? FasterTo, bool Ended);

/// <summary>
/// The open song being played by the players at the seats (docs/flows.md): a detection per player, practice (a
/// stretch that repeats, its speed, waiting for notes), steps back and on, the end of the song, and what is kept
/// when it is left. The play screen draws it and hands it the player's keys; it decides nothing of this itself.
/// One thread (the UI's); nothing here allocates per frame.
/// </summary>
public sealed class PlayRun : IDisposable
{
    /// <summary>A step back or on with the arrow keys, in seconds.</summary>
    public const double SeekStep = 5;
    /// <summary>How far before the place of the pause a run goes on (seconds): time to get ready, and the notes whose
    /// verdicts the pause cut off come again.</summary>
    public const double RunUp = 1.5;

    private readonly AppHost _app;
    private readonly PlayDetection[] _detections;
    private bool _started, _wasHolding;

    /// <param name="practice">Practice mode: a stretch repeats at a chosen speed.</param>
    /// <param name="start">Where practice starts, when a lesson's link opened the song.</param>
    public PlayRun(AppHost app, bool practice, PracticeStart? start = null)
    {
        _app = app;
        var session = app.Session;
        _detections = new PlayDetection[Math.Clamp(session.Parts.Count, 1, EngineAbi.MaxInputs)];
        for (var k = 0; k < _detections.Length; k++) _detections[k] = app.Detection(k);
        if (!practice || session.Song is not { } song)
        {
            foreach (var detection in _detections) detection.JudgeOnce = true;
            return;
        }
        var players = app.Settings.Roster.Players;
        var progress = session.Entry is { } entry && players.Count > 0 && session.Parts.Count > 0
            ? app.Progress.Of(players[0].Id, PartKey.Of(entry, session.Parts[0].Part)) : null;
        Practice = new Practice(song, session.Parts.Count > 0 ? session.Parts[0].Part : null, progress);
        if (start is null) return;
        if (start.Section < Practice.Sections.Count) Practice.From = Practice.To = start.Section;
        Practice.Speed = start.Speed;
        Forced = start.View;
    }

    /// <summary>A detection per place on the screen (one at least, for someone watching).</summary>
    public IReadOnlyList<PlayDetection> Detections => _detections;
    public Practice? Practice { get; }
    /// <summary>The views a lesson forces on the song it opened (null: the profiles' own).</summary>
    public LessonView? Forced { get; private set; }
    /// <summary>How many players have a part to show.</summary>
    public int Count => Math.Min(_detections.Length, _app.Session.Parts.Count);
    /// <summary>Somebody's playing is judged (an instrument is heard, or was).</summary>
    public bool Scored
    {
        get
        {
            foreach (var detection in _detections) if (detection.Listening || detection.Judged > 0) return true;
            return false;
        }
    }
    /// <summary>
    /// The player may move around in the song: in practice, and while nobody's playing is judged. A run that is
    /// judged goes from the top to the end, so its score is about the whole song; to repeat a place there is practice.
    /// </summary>
    public bool CanSeek => Practice is not null || !Scored;
    /// <summary>The song waits for a note (practice's wait mode).</summary>
    public bool Holding { get; private set; }

    /// <summary>Shows the notes a lesson hid (transcribing by ear), to compare with the chart.</summary>
    public void ShowNotes()
    {
        if (Forced is not null) Forced = Forced with { HideNotes = null };
    }

    /// <summary>
    /// The screen is entered: the seats are kept as they are, the song plays (in practice it is ready at the start
    /// of its stretch). Returns how many tones the charts name have nothing to play them yet.
    /// </summary>
    public int Begin()
    {
        var session = _app.Session;
        _app.BeginPlay();
        if (Practice is null)
        {
            session.Speed = 1;
            session.Loop = null;
            session.Clock?.Play();
        }
        else
        {
            Practice.Apply(session);
            if (Practice.Loop) session.SeekChart(Practice.Start - SongSession.LoopLeadIn);
        }
        return session.Entry is { } entry ? _app.SongTones.Unassigned(entry, session.Parts.Select(p => p.Part)) : 0;
    }

    /// <summary>
    /// Every frame, before drawing (the verdicts first, so the views show them this frame): the loop, detection, a
    /// song that waited for a note going on by itself, practice's rounds, the end.
    /// </summary>
    /// <param name="active">The play screen is the one in front (not under the pause menu).</param>
    public PlayFrame Update(bool active)
    {
        var session = _app.Session;
        if (session.Clock is not { } clock) return default;
        var count = Count;
        Holding = Follow(session, _detections.AsSpan(0, count), Practice is { Wait: true }, ref _wasHolding, resume: active);
        float? faster = Practice is { } round && round.Update(session, _detections.AsSpan(0, count)) ? round.Speed : null;
        var playing = clock.IsPlaying;
        _started |= playing;
        var ended = active && _started && !playing && session.Duration > 0 && session.AudioTime >= session.Duration - 0.05;
        return new PlayFrame(faster, ended);
    }

    /// <summary>
    /// A frame of a song that is played and judged, for anything that runs one (a lesson's try too): the loop, the
    /// detections, and a song that was held for a note (<paramref name="wait"/>) goes on once it was played. Returns
    /// whether it is held now.
    /// </summary>
    internal static bool Follow(SongSession session, ReadOnlySpan<PlayDetection> detections, bool wait, ref bool wasHolding, bool resume = true)
    {
        session.Update();
        var holding = false;
        foreach (var detection in detections)
        {
            detection.WaitForNotes = wait;
            detection.Update();
            holding |= detection.Holding;
        }
        if (wasHolding && !holding && resume) session.Clock?.Play();
        wasHolding = holding;
        return holding;
    }

    /// <summary>A step back (−1) or on (1), where the player may (<see cref="CanSeek"/>); in practice it stays inside the stretch that repeats.</summary>
    public void Step(int direction) => Seek(_app.Session.AudioTime + direction * SeekStep);

    /// <summary>To an audio time, where the player may (<see cref="CanSeek"/>).</summary>
    public void Seek(double audioTime)
    {
        if (CanSeek) _app.Session.Seek(audioTime);
    }

    /// <summary>Practice a step slower (−1) or faster (1); nothing outside practice.</summary>
    public void StepSpeed(int direction) => Practice?.Step(_app.Session, direction);

    /// <summary>The song stands (the pause menu opens).</summary>
    public void Pause()
    {
        _app.Session.Clock?.Pause();
        _started = false;
    }

    /// <summary>The song goes on after <see cref="Pause"/>: a judged run from <see cref="RunUp"/> before.</summary>
    public void Resume()
    {
        var session = _app.Session;
        if (!CanSeek) session.SeekChart(session.ChartTime - RunUp);
        session.Clock?.Play();
    }

    /// <summary>The song from the top, or the stretch that repeats from its start, with an empty score.</summary>
    public void Again()
    {
        var session = _app.Session;
        if (session.Loop is { } loop) session.SeekChart(loop.Start - SongSession.LoopLeadIn);
        else session.ToStart();
        Practice?.NewRound();
        foreach (var detection in _detections)
        {
            if (Practice is null) detection.StartOver();
            else detection.ResetScore();
        }
        session.Clock?.Play();
    }

    /// <summary>The sections of the first player's part.</summary>
    public IReadOnlyList<Section> Sections => _app.Session is { Song: { } song, Parts: { Count: > 0 } parts } ? song.SectionsOf(parts[0].Part) : [];

    /// <summary>Which of <see cref="Sections"/> the song is in (before the first one: that).</summary>
    public int SectionNow()
    {
        var sections = Sections;
        var time = _app.Session.ChartTime;
        var now = 0;
        while (now + 1 < sections.Count && sections[now + 1].Start <= time) now++;
        return now;
    }

    /// <summary>How player <paramref name="k"/> did in each of the sections of their part; a section with too few judged notes says nothing.</summary>
    public IReadOnlyList<SectionResult> SectionResults(int k) =>
        k < Count && _app.Session.Song is { } song && _detections[k].Results is { } results ? SectionResult.Of(song, results) : [];

    /// <summary>
    /// The song is left: takes still being recorded are finished (returned: the files that were saved), what
    /// everyone played goes into their progress and the song is closed (<see cref="AppHost.EndPlay"/>).
    /// </summary>
    public IReadOnlyList<string> End()
    {
        var saved = new List<string>();
        foreach (var detection in _detections)
        {
            var recording = detection.RecordingTake;
            detection.StopTake();
            if (recording && detection.LastTake is { } file) saved.Add(file);
        }
        _app.EndPlay([.. _detections.Select(d => d.Results)]);
        return saved;
    }

    public void Dispose()
    {
        foreach (var detection in _detections) detection.Dispose();
    }
}
