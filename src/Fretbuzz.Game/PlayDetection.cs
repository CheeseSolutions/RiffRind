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
            Apply(chart, v);
            if (_takePath is not null) _takeVerdicts.Add(v);
        }

        var clock = _session.Clock;
        var playing = clock is { IsPlaying: true } && !(clock is SongPlayer { IsSeeking: true });
        var now = Monotonic.NowNs();
        var chartTime = _session.ChartTime;
        // A seek, a pause or a jump: drop what's queued and judge again from here.
        var jumped = !double.IsNaN(_lastChartTime) && Math.Abs(chartTime - _lastChartTime) > 0.5;
        if (playing != _wasPlaying || jumped) Restart(chart, chartTime, resetScore: false);
        _wasPlaying = playing;
        _lastChartTime = playing ? chartTime : double.NaN;
        if (!playing) return;
        if (_takePath is not null && now - _lastAnchorNs > 1_000_000_000 && _detector.SampleAt(now) is { } anchor)
        {
            _anchors.Add((chartTime, anchor));
            _lastAnchorNs = now;
        }

        var holds = chart.Holds;
        var cents = chart.Track.CentOffset + _tuningOffset;
        while (_nextHold < holds.Length && holds[_nextHold].Time < chartTime + Lookahead)
        {
            var h = holds[_nextHold];
            if (SampleAt(now, chartTime, h.Time) is not { } at) break;
            if (h.Time >= chartTime - 0.05) _detector.Expect(new ExpectedHold(_nextHold, h.Group, at, h.Midi, h.Others, cents));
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
            if (g.Time >= chartTime - 0.05) _detector.Expect(new ExpectedGroup(_nextGroup, start.Value, start.Value, next, g.Midis, cents, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch));
            _nextGroup++;
        }
    }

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

    private void Restart(ChartData chart, double chartTime, bool resetScore)
    {
        _detector.Clear();
        Results?.ResetFrom(chartTime);
        var i = 0;
        while (i < chart.Groups.Length && chart.Groups[i].Time < chartTime) i++;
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
