using RiffRind.Audio.Engine;
using RiffRind.Charts;
using RiffRind.Play.Playback;
using RiffRind.Play.Takes;
using RiffRind.Songs.Library;

namespace RiffRind.Play;

/// <summary>
/// Judging one player while a song is played (M9): tells the player's <see cref="INoteJudge"/> which of the chart's
/// note groups come up (timed as heard: the calibrated output latency) and writes its verdicts into
/// <see cref="Results"/> for the views. What hears the instrument is the judge's business. UI thread.
/// </summary>
public sealed class PlayDetection : IDisposable
{
    /// <summary>How far ahead of the heard time groups are queued.</summary>
    private const double Lookahead = 0.6;
    private readonly SongSession _session;
    private readonly IPlayerSettings _player;
    private readonly INoteJudge _judge;
    /// <summary>The judge, when it can keep what it hears (null: takes can't be recorded of this instrument).</summary>
    private readonly ITakeSource? _takes;
    private readonly int _part;
    private Chart? _chart;
    private int _nextGroup, _nextHold;
    private double _lastChartTime = double.NaN;
    private bool _wasPlaying;
    // A take being recorded (M9 stage 4: tuning on real playing): anchors map chart time to verifier samples.
    private string? _takePath;
    private readonly List<NoteVerdict> _takeVerdicts = [];
    private long _lastAnchorNs;
    private LibraryEntry? _takeEntry;
    private string _takeTrack = "";

    /// <param name="part">Which of the session's parts this player plays (<see cref="SongSession.Parts"/>).</param>
    /// <param name="judge">What hears the player's instrument; disposed with this.</param>
    public PlayDetection(SongSession session, IPlayerSettings player, INoteJudge judge, int part = 0)
    {
        _player = player;
        _judge = judge;
        _takes = judge as ITakeSource;
        _part = part;
        _session = session;
    }

    private SongPart? Part => _part < _session.Parts.Count ? _session.Parts[_part] : null;

    /// <summary>
    /// Practice, for learning the notes: the song waits at the next note this player has yet to play. Every attack
    /// heard is judged against that note, in turn and whenever it comes (<see cref="INoteJudge.Follow"/>, as played
    /// on purpose): the right one makes the following note the one to play, a
    /// wrong one changes nothing (it counts as a miss in the score). The song plays on up to the note to play and
    /// stops there (<see cref="Holding"/>) until it is played; notes may be played ahead of the song.
    /// </summary>
    public bool WaitForNotes { get; set; }
    /// <summary>
    /// A run through the song: every note is judged once. What has its verdict keeps it when the song stands or steps
    /// back a little; what a pause cut off before its verdict came is judged when the song comes to it again. Off
    /// (practice): a note is judged anew every time it is played.
    /// </summary>
    public bool JudgeOnce { get; set; }
    /// <summary>The song is stopped at a note this player has yet to play. Whoever owns the clock starts it again when nobody holds.</summary>
    public bool Holding => _waiting;
    /// <summary>Seconds of chart time (at full speed) the song plays past a note not played yet before it waits there:
    /// a note played on time is confirmed about a tenth of a second after its attack.</summary>
    public const double WaitGrace = 0.15;
    private bool _waiting, _following;
    // The next group to play and the end of what is followed (the stretch's end, or the song's).
    private int _next, _followEnd;
    // The attack whose verdicts are coming in (a group's strings arrive together).
    private long _attackKey = -1, _attackGroup = -1;
    private int _attackSeen, _attackHits;
    private readonly int[] _attackHeard = new int[16]; // the pitches of the current attack that sounded

    public NoteResults? Results { get; private set; }
    public bool Listening => _judge.Listening;
    public int Judged => Results?.Judged ?? 0;
    public int Hits => Results?.Hits ?? 0;
    public int Streak => Results?.Streak ?? 0;
    /// <summary>Mean timing error of recent hits (seconds; positive = late), NaN when none.</summary>
    public double MeanTiming { get; private set; } = double.NaN;
    private double _timingSum;
    private int _timingCount;

    /// <summary>Call every frame the song is shown; <see cref="Hide"/> when it is not.</summary>
    public void Update()
    {
        var chart = Part?.Chart;
        if (!_player.Detection || chart is null || !_session.EngineRunning || !_judge.Available) { Hide(); return; }

        if (!_judge.Update()) Listen();
        if (!ReferenceEquals(chart, _chart))
        {
            _chart = chart;
            Results = new NoteResults(chart);
            Restart(chart, _session.ChartTime, resetScore: true);
        }

        // Verdicts first (they belong to groups queued earlier).
        while (_judge.TryTake(out var v))
        {
            if (_takePath is not null) _takeVerdicts.Add(v);
            if (v.Attack >= 0) { if (_following) Followed(chart, v); continue; }
            if (_following) continue; // from before the song waited for notes
            Apply(chart, v);
        }

        var clock = _session.Clock;
        var playing = clock is { IsPlaying: true } && !(clock is SongPlayer { IsSeeking: true });
        var now = Monotonic.NowNs();
        var chartTime = _session.ChartTime;
        // A seek, a pause or a jump: drop what's queued and judge again from here. Waiting for notes goes on through a
        // pause that leaves the song where the next note to play is (the song's own stops, the pause menu).
        var jumped = !double.IsNaN(_lastChartTime) && Math.Abs(chartTime - _lastChartTime) > 0.5;
        var toggled = playing != _wasPlaying;
        if (WaitForNotes != _following || jumped || toggled && !(_following && OnTrack(chart, chartTime)))
            Restart(chart, chartTime, resetScore: false);
        // Started by whoever owns the clock: it stops again at the note to play if that still isn't played.
        if (toggled && playing) _waiting = false;
        _wasPlaying = playing;
        _lastChartTime = playing ? chartTime : double.NaN;
        if (playing && _takePath is not null && now - _lastAnchorNs > 1_000_000_000 && _takes!.Anchor(chartTime, now)) _lastAnchorNs = now;
        if (_following)
        {
            if (playing && !_waiting && _next < _followEnd && chartTime >= chart.Groups[_next].Time + WaitGrace * _session.Speed) Wait(chart);
            if (Results is { } results)
            {
                results.Next = _next < _followEnd ? _next : -1;
                results.Waiting = _waiting;
            }
            return;
        }
        if (Results is { Next: >= 0 } shown) (shown.Next, shown.Waiting) = (-1, false);
        if (!playing) return;

        var holds = chart.Holds;
        // Practice judges only the stretch that repeats: its lead-in is for getting ready, and what comes after its
        // end is never reached.
        var (from, to) = JudgedRange(chart);
        while (_nextHold < holds.Length && holds[_nextHold].Time < chartTime + Lookahead)
        {
            var h = holds[_nextHold];
            var at = HeardAt(now, chartTime, h.Time);
            var judged = h.Time >= chartTime - 0.05 && h.Time >= from && h.Time < to && (!JudgeOnce || Results!.HoldState[_nextHold] == NoteState.Pending);
            if (!(judged ? _judge.ExpectHold(chart, _nextHold, at) : _judge.Places(at))) break;
            _nextHold++;
        }
        var groups = chart.Groups;
        while (_nextGroup < groups.Length && groups[_nextGroup].Time < chartTime + Lookahead)
        {
            var g = groups[_nextGroup];
            var start = HeardAt(now, chartTime, g.Time);
            var next = _nextGroup + 1 < groups.Length ? HeardAt(now, chartTime, groups[_nextGroup + 1].Time) : long.MaxValue;
            var judged = g.Time >= chartTime - 0.05 && g.Time >= from && g.Time < to && (!JudgeOnce || Results!.Open(_nextGroup));
            if (!(judged ? _judge.ExpectGroup(chart, _nextGroup, start, next) : _judge.Places(start))) break;
            _nextGroup++;
        }
    }

    /// <summary>
    /// Where practice starts judging a stretch that starts at <paramref name="start"/>: there, or at the start of a quick
    /// run that leads into it (notes at most <see cref="PickupGap"/> apart, begun at most <see cref="PickupLength"/>
    /// before). Charts may mark a section in the middle of its pickup (Hurricane's Riff: on the fifth note of the run
    /// into it); the run belongs to the stretch, what comes before it is the lead-in.
    /// </summary>
    internal static double JudgedFrom(NoteGroup[] groups, double start)
    {
        var i = 0;
        while (i < groups.Length && groups[i].Time < start - 0.01) i++;
        var j = i;
        while (j > 0 && j < groups.Length && groups[j].Time - groups[j - 1].Time <= PickupGap && start - groups[j - 1].Time <= PickupLength) j--;
        // A run going on further back is a passage the stretch cuts, not a pickup: judged from the section's start.
        var pickup = j < i && (j == 0 || groups[j].Time - groups[j - 1].Time > PickupGap);
        return (pickup ? groups[j].Time : start) - 0.01;
    }

    private const double PickupGap = 0.15, PickupLength = 1.0;

    /// <summary>The chart times judged: in practice the stretch (from its pickup, <see cref="JudgedFrom"/>), otherwise everything.</summary>
    private (double From, double To) JudgedRange(Chart chart) =>
        _session.Loop is { } loop ? (JudgedFrom(chart.Groups, loop.Start), loop.End) : (double.NegativeInfinity, double.PositiveInfinity);

    /// <summary>When chart time <paramref name="t"/> is heard (and played): now + (t − chartTime), on the monotonic clock.</summary>
    private long HeardAt(long nowNs, double chartTime, double t) => nowNs + (long)((t - chartTime) / _session.Speed * 1e9);

    private void Apply(Chart chart, in NoteVerdict v)
    {
        if (Results is not { } results) return;
        var at = _session.ViewTime;
        if (v.Kind == NoteVerdictKind.Hold)
        {
            if (v.Id >= 0 && v.Id < chart.Holds.Length) results.SetHold(v.Id, v.Hit, at);
            return;
        }
        if (v.Id < 0 || v.Id >= chart.Groups.Length) return;
        var g = chart.Groups[v.Id];
        for (var i = g.First; i < g.First + g.Count; i++)
            if (chart.GroupOfNote[i] == v.Id && (v.Pitch < 0 || chart.Sounds[i].Attack == v.Pitch)) results.Set(i, v.Hit, v.TimingError, at);
        results.Count(v.Hit, v.TimingError, at);
        if (v.Hit && !double.IsNaN(v.TimingError))
        {
            // A running mean over about the last 20 hits.
            if (_timingCount < 20) _timingCount++;
            _timingSum += (v.TimingError - _timingSum) / _timingCount;
            MeanTiming = _timingSum;
        }
    }

    /// <summary>Whether a group counts as played while waiting (<see cref="Analysis.Detection.NoteVerifier.Enough"/>).</summary>
    internal static bool Enough(int hits, int strings) => Analysis.Detection.NoteVerifier.Enough(hits, strings);

    private bool OnTrack(Chart chart, double chartTime) => OnTrack(chart.Groups, _next, _followEnd, chartTime);

    /// <summary>
    /// The song stands where the note to play (<paramref name="next"/>) is: between the note before it in the chart and
    /// just after it, so waiting goes on. Anywhere else (Restart, a seek while paused) following starts again from
    /// there. The note before counts even when following started at <paramref name="next"/>: a song moved back to the
    /// top must not go on waiting at a note far ahead, with everything before it let through.
    /// </summary>
    internal static bool OnTrack(NoteGroup[] groups, int next, int end, double chartTime)
    {
        if (next >= end) return next > 0 && chartTime >= groups[next - 1].Time - 0.3;
        return chartTime <= groups[next].Time + 0.3 && (next == 0 || chartTime >= groups[next - 1].Time - 0.3);
    }

    /// <summary>Stops the song at the note to play.</summary>
    private void Wait(Chart chart)
    {
        _waiting = true;
        _session.Clock?.Pause();
        _session.SeekChart(chart.Groups[_next].Time);
    }

    /// <summary>A verdict on an attack while following: once all of its strings are in, it played the group or it didn't.</summary>
    private void Followed(Chart chart, in NoteVerdict v)
    {
        if (v.Kind != NoteVerdictKind.Attack || v.Id < 0 || v.Id >= chart.Groups.Length) return;
        if (v.Attack != _attackKey || v.Id != _attackGroup)
        {
            (_attackKey, _attackGroup) = (v.Attack, v.Id);
            _attackSeen = _attackHits = 0;
        }
        _attackSeen++;
        if (v.Hit && _attackHits < _attackHeard.Length) _attackHeard[_attackHits] = v.Pitch;
        if (v.Hit) _attackHits++;
        var unpitched = v.Pitch < 0;
        if (_attackSeen < (unpitched ? 1 : Math.Max(1, v.Size))) return;
        var played = unpitched ? _attackHits > 0 : Enough(_attackHits, _attackSeen);
        var at = _session.ViewTime;
        if (!played)
        {
            Results?.Wrong(_attackHeard.AsSpan(0, Math.Min(_attackHits, _attackHeard.Length))); // the song keeps waiting, the views show what is missing
            return;
        }
        var group = v.Id;
        if (Results is { } results)
        {
            var g = chart.Groups[group];
            for (var i = g.First; i < g.First + g.Count; i++)
                if (chart.GroupOfNote[i] == group) results.Set(i, true, double.NaN, at);
            results.Count(true, double.NaN, at);
        }
        _next = Math.Max(_next, group + 1);
        _waiting = false;
    }

    private void Restart(Chart chart, double chartTime, bool resetScore)
    {
        _judge.Clear();
        _following = WaitForNotes;
        _waiting = false;
        if (!JudgeOnce) Results?.ResetFrom(chartTime);
        var i = 0;
        while (i < chart.Groups.Length && chart.Groups[i].Time < chartTime) i++;
        _nextGroup = i;
        i = 0;
        while (i < chart.Holds.Length && chart.Holds[i].Time < chartTime) i++;
        _nextHold = i;
        _lastChartTime = double.NaN;
        if (_following)
        {
            var groups = chart.Groups;
            var (from, to) = JudgedRange(chart);
            var start = 0;
            while (start < groups.Length && (groups[start].Time < chartTime - 0.05 || groups[start].Time < from)) start++;
            var end = start;
            while (end < groups.Length && groups[end].Time < to) end++;
            (_next, _followEnd) = (start, end);
            _attackKey = _attackGroup = -1;
            _judge.Follow(chart, start, end);
        }
        if (resetScore) ResetScore();
    }

    /// <summary>The song starts over: no note has a verdict and the score is empty.</summary>
    public void StartOver()
    {
        _judge.Clear(); // (verdicts still on their way are of the run before)
        Results?.ResetFrom(double.NegativeInfinity);
        ResetScore();
    }

    public void ResetScore()
    {
        Results?.ResetScore();
        _timingSum = 0;
        _timingCount = 0;
        MeanTiming = double.NaN;
    }

    /// <summary>(Re)starts the judge: what it was told to expect is gone, so the chart is queued again from here.</summary>
    private void Listen()
    {
        StopTake();
        if (!_judge.Start()) return;
        if (_chart is not null) Restart(_chart, _session.ChartTime, resetScore: false);
    }

    public bool RecordingTake => _takePath is not null;
    /// <summary>A take can be recorded of what this player plays (the instrument is listened to).</summary>
    public bool CanRecordTake => _takes is not null;
    public string? LastTake { get; private set; }

    /// <summary>
    /// Starts a take at <paramref name="path"/>: the judge keeps what it hears there (a guitar's: a mono WAV; the
    /// folder is created), the chart alignment goes next to it when the take stops (<see cref="TakeSidecar"/>).
    /// </summary>
    public void StartTake(string path)
    {
        if (_session.Entry is not { } entry || Part is not { } part || _takes is null || !_takes.StartTake(path)) return;
        _takePath = path;
        _takeEntry = entry;
        _takeTrack = part.Part.Name;
        _takeVerdicts.Clear();
        _lastAnchorNs = 0;
    }

    /// <summary>Stops the take and writes its sidecar (song, track, alignment, live verdicts) next to it.</summary>
    public void StopTake()
    {
        if (_takePath is not { } path) return;
        var take = _takes?.StopTake();
        _takePath = null;
        if (take is null || _takeEntry is null) return;
        new TakeSidecar
        {
            SongPath = _takeEntry.Path,
            SongIndex = _takeEntry.Index,
            SongFormat = _takeEntry.Format,
            Title = _takeEntry.Title,
            Track = _takeTrack,
            SampleRate = take.SampleRate,
            Strictness = take.Strictness,
            TuningOffsetCents = take.TuningOffsetCents,
            NoiseRms = take.NoiseRms,
            Anchors = take.Anchors,
            Verdicts = [.. _takeVerdicts.Select(v => new TakeVerdict(v.Kind.ToString(), v.Id, v.Pitch, v.Hit))],
        }.Write(TakeSidecar.PathFor(path));
        LastTake = path;
    }

    public void Hide()
    {
        StopTake();
        if (_judge.Listening) _judge.Stop();
        _wasPlaying = false;
        _lastChartTime = double.NaN;
    }

    public void Dispose()
    {
        StopTake();
        _judge.Dispose();
    }
}
