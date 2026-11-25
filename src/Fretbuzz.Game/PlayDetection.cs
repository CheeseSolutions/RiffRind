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
    private readonly IEngine _engine;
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
    public PlayDetection(IEngine engine, SongSession session, Func<EngineStatus> status, ISessionSettings settings, IPlayerSettings player, int part = 0)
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
    /// Practice: a missed note stops the song there until it is played (<see cref="Holding"/>). The miss is known a
    /// moment after the note, so the song steps back to it; notes played in time pass without a stop. Every note is
    /// judged as played on purpose (<see cref="ExpectedGroup.Deliberate"/>): its own attack, at least the normal rules.
    /// </summary>
    public bool WaitForNotes { get; set; }
    /// <summary>The song is stopped at a note this player has yet to play. Whoever owns the clock starts it again when nobody holds.</summary>
    public bool Holding => _holdGroup >= 0;
    // Attempts at the held note are expected back to back, each with its own id from here up.
    private const long AttemptBase = 1L << 40;
    private const double AttemptSeconds = 0.2;
    private int _holdGroup = -1, _doneThrough = -1, _attemptHits, _attemptSeen;
    private long _attemptId = AttemptBase, _attemptNext, _attemptJudging = -1;
    // The group whose verdicts are coming in (a group's strings arrive together).
    private long _judging = -1;
    private int _judgedSeen, _judgedHits;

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
            Results = new NoteResults(chart);
            Restart(chart, _session.ChartTime, resetScore: true);
        }

        // Verdicts first (they belong to groups queued earlier).
        while (_detector.TryTake(out var v))
        {
            if (v.GroupId >= AttemptBase) { Attempt(chart, v); continue; }
            if (_holdGroup >= 0) continue; // from before the stop
            Apply(chart, v);
            // A missed note stops the song: a group's strings are judged together, and it is missed as it would not
            // release the song either (see Enough).
            if (WaitForNotes && v.Kind == VerdictKind.Attack && v.GroupId > _doneThrough && v.GroupId < chart.Groups.Length)
            {
                if (v.GroupId != _judging) (_judging, _judgedSeen, _judgedHits) = (v.GroupId, 0, 0);
                _judgedSeen++;
                if (v.Hit) _judgedHits++;
                if (_judgedSeen >= Math.Max(1, v.GroupSize) && !Enough(_judgedHits, _judgedSeen))
                {
                    Hold(chart, (int)v.GroupId);
                    continue;
                }
            }
            if (_takePath is not null) _takeVerdicts.Add(v);
        }
        if (!WaitForNotes && _holdGroup >= 0) _holdGroup = -1;

        var clock = _session.Clock;
        var playing = clock is { IsPlaying: true } && !(clock is SongPlayer { IsSeeking: true });
        var now = Monotonic.NowNs();
        var chartTime = _session.ChartTime;
        // A seek, a pause or a jump: drop what's queued and judge again from here.
        var jumped = !double.IsNaN(_lastChartTime) && Math.Abs(chartTime - _lastChartTime) > 0.5;
        if (playing != _wasPlaying || jumped)
        {
            // Someone started the song while it waited (the pause menu's Resume or Restart, a seek): the wait is
            // over, and the notes from here are judged again; the held note too, if the song starts from it.
            if (playing) _holdGroup = -1;
            Restart(chart, chartTime, resetScore: false);
        }
        _wasPlaying = playing;
        _lastChartTime = playing ? chartTime : double.NaN;
        if (!playing)
        {
            if (_holdGroup >= 0) ExpectAttempts(chart, now);
            return;
        }
        if (_takePath is not null && now - _lastAnchorNs > 1_000_000_000 && _detector.SampleAt(now) is { } anchor)
        {
            _anchors.Add((chartTime, anchor));
            _lastAnchorNs = now;
        }

        var holds = chart.Holds;
        var cents = chart.Track.CentOffset + _tuningOffset;
        // Practice judges only the stretch that repeats: its lead-in is for getting ready, and what comes after its
        // end is never reached (a miss there stopped the song outside the stretch).
        var (from, to) = _session.Loop is { } loop ? (JudgedFrom(chart.Groups, loop.Start), loop.End) : (double.NegativeInfinity, double.PositiveInfinity);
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
            // Waiting for notes is for learning them: every note must be played on purpose, each with its own attack
            // (a pluck doesn't carry the notes after it, a string ringing on doesn't count).
            if (g.Time >= chartTime - 0.05 && g.Time >= from && g.Time < to)
                _detector.Expect(new ExpectedGroup(_nextGroup, start.Value, start.Value, next, g.Midis, cents, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch) { Deliberate = WaitForNotes });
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
            if (chart.GroupOfNote[i] == v.GroupId && (v.Midi < 0 || DetectionPlan.AttackPitch(chart.Notes[i], chart.Track) == v.Midi)) results.Set(i, v.Hit, v.TimingError, at);
        results.Count(v.Hit, v.TimingError, at);
        if (v.Hit && !double.IsNaN(v.TimingError))
        {
            // A running mean over about the last 20 hits.
            if (_timingCount < 20) _timingCount++;
            _timingSum += (v.TimingError - _timingSum) / _timingCount;
            MeanTiming = _timingSum;
        }
    }

    /// <summary>Stops the song at a missed group and steps back to it.</summary>
    /// <summary>
    /// Whether a group counts as played for waiting: every string of a single note or dyad, all but one of three or
    /// four strings, three quarters of a bigger chord (a chord's strings are heard less surely than a single note).
    /// </summary>
    internal static bool Enough(int hits, int strings) => strings <= 2 ? hits == strings : strings <= 4 ? hits >= strings - 1 : 4 * hits >= 3 * strings;

    private void Hold(ChartData chart, int group)
    {
        _holdGroup = group;
        _attemptNext = 0;
        _attemptJudging = -1;
        _session.Clock?.Pause();
        _session.SeekChart(chart.Groups[group].Time);
        _detector.Clear();
    }

    /// <summary>While the song is stopped at a note: the note is expected again and again, a fifth of a second each.</summary>
    private void ExpectAttempts(ChartData chart, long nowNs)
    {
        if (_detector.SampleAt(nowNs) is not { } nowSample) return;
        var g = chart.Groups[_holdGroup];
        var step = (long)(AttemptSeconds * _rate);
        if (_attemptNext < nowSample) _attemptNext = nowSample + step / 2;
        var cents = chart.Track.CentOffset + _tuningOffset;
        while (_attemptNext < nowSample + 2 * step)
        {
            _detector.Expect(new ExpectedGroup(_attemptId++, _attemptNext, _attemptNext, _attemptNext + step, g.Midis, cents, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch) { Deliberate = true });
            _attemptNext += step;
        }
    }

    /// <summary>A verdict on an attempt at the held note: when its strings were played on purpose, the song may go on.</summary>
    private void Attempt(ChartData chart, in Verdict v)
    {
        if (_holdGroup < 0 || v.Kind != VerdictKind.Attack) return;
        if (v.GroupId != _attemptJudging)
        {
            _attemptJudging = v.GroupId;
            _attemptHits = _attemptSeen = 0;
        }
        _attemptSeen++;
        if (v.Hit) _attemptHits++;
        if (_attemptSeen < Math.Max(1, v.GroupSize) || !Enough(_attemptHits, _attemptSeen)) return;
        var g = chart.Groups[_holdGroup];
        var at = _session.ViewTime;
        if (Results is { } results)
        {
            for (var i = g.First; i < g.First + g.Count; i++)
                if (chart.GroupOfNote[i] == _holdGroup) results.Set(i, true, double.NaN, at);
            results.Count(true, double.NaN, at);
        }
        _doneThrough = _holdGroup;
        _holdGroup = -1;
        _detector.Clear();
    }

    private void Restart(ChartData chart, double chartTime, bool resetScore)
    {
        _detector.Clear();
        // The note the song just waited for was played (its time is where the song stands): it stays as it is.
        var waited = _doneThrough >= 0 && _doneThrough < chart.Groups.Length && Math.Abs(chart.Groups[_doneThrough].Time - chartTime) < 0.3;
        if (!waited) _doneThrough = -1;
        Results?.ResetFrom(waited ? chart.Groups[_doneThrough].Time + 0.002 : chartTime);
        var i = 0;
        while (i < chart.Groups.Length && chart.Groups[i].Time < chartTime) i++;
        if (waited) i = Math.Max(i, _doneThrough + 1);
        _nextGroup = i;
        i = 0;
        while (i < chart.Holds.Length && chart.Holds[i].Time < chartTime) i++;
        _nextHold = i;
        _lastChartTime = double.NaN;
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

    /// <summary>Starts recording what detection hears, with the chart alignment, into the takes folder.</summary>
    public void StartTake()
    {
        if (!_detector.Running || _session.Entry is not { } entry || Part is not { } part) return;
        var folder = Path.Combine(_settings.RecordingFolder, "Takes");
        Directory.CreateDirectory(folder);
        var name = string.Concat($"{DateTime.Now:yyyy-MM-dd_HH-mm-ss} {entry.Title}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        _takePath = Path.Combine(folder, name + ".wav");
        _takeEntry = entry;
        _takeTrack = part.Track.Name;
        _anchors.Clear();
        _takeVerdicts.Clear();
        _lastAnchorNs = 0;
        _detector.StartRecording(_takePath);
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
