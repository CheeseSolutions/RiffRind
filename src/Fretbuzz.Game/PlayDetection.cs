using Fretbuzz.Formats.Wav;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Engine;
using Fretbuzz.Game.Playback;
using Fretbuzz.Game.Takes;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.Game;

/// <summary>
/// Note detection for one player while a song is played (M9): queues the chart's upcoming note groups on a <see cref="LiveDetector"/>
/// (timed as heard: the calibrated output latency, the same input delay convention as the calibration) and writes
/// the verdicts into <see cref="Results"/> for the views. UI thread.
/// </summary>
public sealed class PlayDetection : IDisposable
{
    /// <summary>How far ahead of the heard time groups are queued.</summary>
    private const double Lookahead = 0.6;
    private readonly IEngineStreams _engine;
    private readonly SongSession _session;
    private readonly Func<EngineStatus> _status;
    private readonly ISessionSettings _settings;
    private readonly IPlayerSettings _player;
    private readonly int _part;
    private readonly LiveDetector _detector = new();
    private EngineTap? _tap;
    private int _tapInput = -1, _rate;
    private ChartData? _chart;
    private int _nextGroup, _nextHold;
    private double _lastChartTime = double.NaN;
    private bool _wasPlaying;
    // A take being recorded (M9 stage 4: tuning on real playing): anchors map chart time to verifier samples.
    private string? _takePath;
    private readonly List<(double Chart, long Sample)> _anchors = [];
    private readonly List<Verdict> _takeVerdicts = [];
    private long _lastAnchorNs;
    private LibraryEntry? _takeEntry;
    private string _takeTrack = "";
    private double _tuningOffset;

    /// <param name="part">Which of the session's parts this player plays (<see cref="SongSession.Parts"/>).</param>
    public PlayDetection(IEngineStreams engine, SongSession session, Func<EngineStatus> status, ISessionSettings settings, IPlayerSettings player, int part = 0)
    {
        _player = player;
        _part = part;
        _engine = engine;
        _session = session;
        _status = status;
        _settings = settings;
    }

    private SongPart? Part => _part < _session.Parts.Count ? _session.Parts[_part] : null;

    /// <summary>
    /// Practice, for learning the notes: the song waits at the next note this player has yet to play. Every attack
    /// heard is judged against that note, in turn and whenever it comes (<see cref="NoteVerifier.Follow"/>; as played
    /// on purpose, <see cref="ExpectedGroup.Deliberate"/>): the right one makes the following note the one to play, a
    /// wrong one changes nothing (it counts as a miss in the score). The song plays on up to the note to play and
    /// stops there (<see cref="Holding"/>) until it is played; notes may be played ahead of the song.
    /// </summary>
    public bool WaitForNotes { get; set; }
    /// <summary>The song is stopped at a note this player has yet to play. Whoever owns the clock starts it again when nobody holds.</summary>
    public bool Holding => _waiting;
    /// <summary>How far (seconds of playing) the song may pass the note to play before it stops there: a note played on time is confirmed about a tenth of a second after its attack.</summary>
    private const double WaitGrace = 0.15;
    private bool _waiting, _following;
    private FollowNote[]? _followNotes;
    // The next group to play and the end of what is followed (the stretch's end, or the song's).
    private int _next, _followStart, _followEnd;
    // The attack whose verdicts are coming in (a group's strings arrive together).
    private long _attackKey = -1, _attackGroup = -1;
    private int _attackSeen, _attackHits;
    private readonly int[] _attackHeard = new int[16]; // the pitches of the current attack that sounded

    public NoteResults? Results { get; private set; }
    public bool Listening => _detector.Running;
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
        var s = _player;
        var status = _status();
        var chart = Part?.Chart;
        var input = s.Input;
        if (!s.Detection || chart is null || !_session.EngineRunning || input < 0) { Hide(); return; }

        var rate = (int)status.SampleRate;
        if (!_detector.Running || input != _tapInput || rate != _rate) Listen(input, rate, status);
        _detector.Strictness = s.Strictness;
        // The calibrated guitar: its noise floor (when measured on this input) and how far it sits from the tuning.
        var guitar = s.Guitar;
        _detector.NoiseFloor = guitar?.NoiseRms ?? 0;
        _tuningOffset = guitar?.TuningOffsetCents ?? 0;
        if (!ReferenceEquals(chart, _chart))
        {
            _chart = chart;
            _followNotes = null;
            Results = new NoteResults(chart);
            Restart(chart, _session.ChartTime, resetScore: true);
        }

        // Verdicts first (they belong to groups queued earlier).
        while (_detector.TryTake(out var v))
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
        if (playing && _takePath is not null && now - _lastAnchorNs > 1_000_000_000 && _detector.SampleAt(now) is { } anchor)
        {
            _anchors.Add((chartTime, anchor));
            _lastAnchorNs = now;
        }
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
        var cents = chart.Track.CentOffset + _tuningOffset;
        // Practice judges only the stretch that repeats: its lead-in is for getting ready, and what comes after its
        // end is never reached.
        var (from, to) = JudgedRange(chart);
        while (_nextHold < holds.Length && holds[_nextHold].Time < chartTime + Lookahead)
        {
            var h = holds[_nextHold];
            if (SampleAt(now, chartTime, h.Time) is not { } at) break;
            if (h.Time >= chartTime - 0.05 && h.Time >= from && h.Time < to) _detector.Expect(new ExpectedHold(_nextHold, h.Group, at, h.Midi, h.Others, cents));
            _nextHold++;
        }
        var groups = chart.Groups;
        while (_nextGroup < groups.Length && groups[_nextGroup].Time < chartTime + Lookahead)
        {
            var g = groups[_nextGroup];
            var start = SampleAt(now, chartTime, g.Time);
            if (start is null) break;
            long next = long.MaxValue;
            if (_nextGroup + 1 < groups.Length && SampleAt(now, chartTime, groups[_nextGroup + 1].Time) is { } n) next = n;
            if (g.Time >= chartTime - 0.05 && g.Time >= from && g.Time < to)
                _detector.Expect(new ExpectedGroup(_nextGroup, start.Value, start.Value, next, g.Midis, cents, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch));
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
    private (double From, double To) JudgedRange(ChartData chart) =>
        _session.Loop is { } loop ? (JudgedFrom(chart.Groups, loop.Start), loop.End) : (double.NegativeInfinity, double.PositiveInfinity);

    /// <summary>The detector's sample index for chart time <paramref name="t"/>, heard (and played) at now + (t − chartTime).</summary>
    private long? SampleAt(long nowNs, double chartTime, double t) =>
        _detector.SampleAt(nowNs + (long)((t - chartTime) / _session.Speed * 1e9));

    private void Apply(ChartData chart, in Verdict v)
    {
        if (Results is not { } results) return;
        var at = _session.ViewTime;
        if (v.Kind == VerdictKind.Hold)
        {
            if (v.GroupId >= 0 && v.GroupId < chart.Holds.Length) results.SetHold((int)v.GroupId, v.Hit, at);
            return;
        }
        if (v.GroupId < 0 || v.GroupId >= chart.Groups.Length) return;
        var g = chart.Groups[v.GroupId];
        for (var i = g.First; i < g.First + g.Count; i++)
            if (chart.GroupOfNote[i] == v.GroupId && (v.Midi < 0 || chart.Track.AttackPitch(chart.Notes[i]) == v.Midi)) results.Set(i, v.Hit, v.TimingError, at);
        results.Count(v.Hit, v.TimingError, at);
        if (v.Hit && !double.IsNaN(v.TimingError))
        {
            // A running mean over about the last 20 hits.
            if (_timingCount < 20) _timingCount++;
            _timingSum += (v.TimingError - _timingSum) / _timingCount;
            MeanTiming = _timingSum;
        }
    }

    /// <summary>Whether a group counts as played while waiting (<see cref="NoteVerifier.Enough"/>).</summary>
    internal static bool Enough(int hits, int strings) => NoteVerifier.Enough(hits, strings);

    private bool OnTrack(ChartData chart, double chartTime) => OnTrack(chart.Groups, _next, _followEnd, chartTime);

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
    private void Wait(ChartData chart)
    {
        _waiting = true;
        _session.Clock?.Pause();
        _session.SeekChart(chart.Groups[_next].Time);
    }

    /// <summary>A verdict on an attack while following: once all of its strings are in, it played the group or it didn't.</summary>
    private void Followed(ChartData chart, in Verdict v)
    {
        if (v.Kind != VerdictKind.Attack || v.GroupId < 0 || v.GroupId >= chart.Groups.Length) return;
        if (v.Attack != _attackKey || v.GroupId != _attackGroup)
        {
            (_attackKey, _attackGroup) = (v.Attack, v.GroupId);
            _attackSeen = _attackHits = 0;
        }
        _attackSeen++;
        if (v.Hit && _attackHits < _attackHeard.Length) _attackHeard[_attackHits] = v.Midi;
        if (v.Hit) _attackHits++;
        var unpitched = v.Midi < 0;
        if (_attackSeen < (unpitched ? 1 : Math.Max(1, v.GroupSize))) return;
        var played = unpitched ? _attackHits > 0 : Enough(_attackHits, _attackSeen);
        var at = _session.ViewTime;
        if (!played)
        {
            Results?.Wrong(_attackHeard.AsSpan(0, Math.Min(_attackHits, _attackHeard.Length))); // the song keeps waiting, the views show what is missing
            return;
        }
        var group = (int)v.GroupId;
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

    private void Restart(ChartData chart, double chartTime, bool resetScore)
    {
        _detector.Clear();
        _following = WaitForNotes;
        _waiting = false;
        Results?.ResetFrom(chartTime);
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
            if (_followNotes is null || _followNotes.Length != groups.Length)
                _followNotes = [.. groups.Select((g, k) => DetectionPlan.BendRange(chart, k) is var (low, high)
                    ? new FollowNote(k, g.Midis, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch) { BendLow = low, BendHigh = high } : default)];
            var (from, to) = JudgedRange(chart);
            var start = 0;
            while (start < groups.Length && (groups[start].Time < chartTime - 0.05 || groups[start].Time < from)) start++;
            var end = start;
            while (end < groups.Length && groups[end].Time < to) end++;
            (_next, _followStart, _followEnd) = (start, start, end);
            _attackKey = _attackGroup = -1;
            _detector.Follow(_followNotes, start, end, chart.Track.CentOffset + _tuningOffset);
        }
        if (resetScore) ResetScore();
    }

    public void ResetScore()
    {
        Results?.ResetScore();
        _timingSum = 0;
        _timingCount = 0;
        MeanTiming = double.NaN;
    }

    private void Listen(int input, int rate, EngineStatus status)
    {
        StopTake();
        StopListening();
        _tap = _engine.OpenTap(TapSpec.Of(65536, TapSource.Input(input)));
        if (_tap is null) return;
        _tapInput = input;
        _rate = rate;
        // An input frame reaches the engine one block plus the capture latency after it was played (as calibrated).
        var inputDelayNs = (long)((status.Frames + Math.Max(0, status.CaptureLatencyFrames)) / status.SampleRate * 1e9);
        _detector.Start(_tap.Ring, rate, inputDelayNs);
        if (_chart is not null) Restart(_chart, _session.ChartTime, resetScore: false);
    }

    private void StopListening()
    {
        _detector.Stop();
        _tap?.Dispose();
        _tap = null;
        _tapInput = -1;
    }

    public bool RecordingTake => _takePath is not null;
    public string? LastTake { get; private set; }

    /// <summary>
    /// Starts recording what detection hears into a mono WAV at <paramref name="path"/> (its folder is created); the
    /// chart alignment goes next to it when the take stops (<see cref="TakeSidecar"/>).
    /// </summary>
    public void StartTake(string path)
    {
        if (!_detector.Running || _session.Entry is not { } entry || Part is not { } part) return;
        _takePath = path;
        _takeEntry = entry;
        _takeTrack = part.Track.Name;
        _anchors.Clear();
        _takeVerdicts.Clear();
        _lastAnchorNs = 0;
        _detector.StartRecording(rate =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            return new WavWriter(path, 1, rate);
        });
    }

    /// <summary>Stops the take and writes its sidecar (song, track, alignment, live verdicts) next to the WAV.</summary>
    public void StopTake()
    {
        if (_takePath is not { } path) return;
        var recordingBase = _detector.RecordingBase;
        _detector.StopRecording();
        _takePath = null;
        if (recordingBase < 0 || _takeEntry is null) return;
        new TakeSidecar
        {
            SongPath = _takeEntry.Path,
            SongIndex = _takeEntry.Index,
            SongFormat = _takeEntry.Format,
            Title = _takeEntry.Title,
            Track = _takeTrack,
            SampleRate = _rate,
            Strictness = _player.Strictness.ToString(),
            TuningOffsetCents = _tuningOffset,
            NoiseRms = _detector.NoiseFloor,
            Anchors = [.. _anchors.Select(a => (a.Chart, a.Sample - recordingBase))],
            Verdicts = [.. _takeVerdicts.Select(v => new TakeVerdict(v.Kind.ToString(), v.GroupId, v.Midi, v.Hit))],
        }.Write(TakeSidecar.PathFor(path));
        LastTake = path;
    }

    public void Hide()
    {
        StopTake();
        if (_detector.Running) StopListening();
        _wasPlaying = false;
        _lastChartTime = double.NaN;
    }

    public void Dispose()
    {
        StopTake();
        StopListening();
    }
}
