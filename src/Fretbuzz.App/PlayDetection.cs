using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio;
using Fretbuzz.Engine;
using Fretbuzz.Views;

namespace Fretbuzz.App;

/// <summary>
/// Note detection in the Play tab (M9): queues the chart's upcoming note groups on a <see cref="LiveDetector"/>
/// (timed as heard: the calibrated output latency, the same input delay convention as the calibration) and writes
/// the verdicts into <see cref="Results"/> for the views. UI thread.
/// </summary>
internal sealed class PlayDetection : IDisposable
{
    /// <summary>How far ahead of the heard time groups are queued.</summary>
    private const double Lookahead = 0.6;
    private readonly IEngine _engine;
    private readonly SongSession _session;
    private readonly Func<EngineStatus> _status;
    private readonly Func<Settings> _settings;
    private readonly LiveDetector _detector = new();
    private NativeFloatRing _tap;
    private int _tapInput = -1, _rate;
    private ChartData? _chart;
    private int _nextGroup;
    private double _lastChartTime = double.NaN;
    private bool _wasPlaying;

    public PlayDetection(IEngine engine, SongSession session, Func<EngineStatus> status, Func<Settings> settings)
    {
        _engine = engine;
        _session = session;
        _status = status;
        _settings = settings;
    }

    public NoteResults? Results { get; private set; }
    public bool Listening => _detector.Running;
    public int Judged { get; private set; }
    public int Hits { get; private set; }
    public int Streak { get; private set; }
    /// <summary>Mean timing error of recent hits (seconds; positive = late), NaN when none.</summary>
    public double MeanTiming { get; private set; } = double.NaN;
    private double _timingSum;
    private int _timingCount;

    /// <summary>Call every frame the Play tab shows; <see cref="Hide"/> when it doesn't.</summary>
    public void Update()
    {
        var s = _settings();
        var status = _status();
        var chart = _session.Chart;
        if (!s.Detection || chart is null || !_session.EngineRunning || s.Inputs.Count == 0) { Hide(); return; }

        var input = Math.Clamp(s.TunerInput, 0, s.Inputs.Count - 1);
        var rate = (int)status.SampleRate;
        if (!_detector.Running || input != _tapInput || rate != _rate) Listen(input, rate, status);
        _detector.Strictness = s.Strictness;
        if (!ReferenceEquals(chart, _chart))
        {
            _chart = chart;
            Results = new NoteResults(chart);
            Restart(chart, _session.ChartTime, resetScore: true);
        }

        // Verdicts first (they belong to groups queued earlier).
        while (_detector.TryTake(out var v)) Apply(chart, v);

        var clock = _session.Clock;
        var playing = clock is { IsPlaying: true } && !(clock is Fretbuzz.Songs.Playback.SongPlayer { IsSeeking: true });
        var now = Monotonic.NowNs();
        var chartTime = _session.ChartTime;
        // A seek, a pause or a jump: drop what's queued and judge again from here.
        var jumped = !double.IsNaN(_lastChartTime) && Math.Abs(chartTime - _lastChartTime) > 0.5;
        if (playing != _wasPlaying || jumped) Restart(chart, chartTime, resetScore: false);
        _wasPlaying = playing;
        _lastChartTime = playing ? chartTime : double.NaN;
        if (!playing) return;

        var groups = chart.Groups;
        while (_nextGroup < groups.Length && groups[_nextGroup].Time < chartTime + Lookahead)
        {
            var g = groups[_nextGroup];
            var start = SampleAt(now, chartTime, g.Time);
            if (start is null) break;
            long next = long.MaxValue;
            if (_nextGroup + 1 < groups.Length && SampleAt(now, chartTime, groups[_nextGroup + 1].Time) is { } n) next = n;
            if (g.Time >= chartTime - 0.05) _detector.Expect(new ExpectedGroup(_nextGroup, start.Value, start.Value, next, g.Midis, chart.Track.CentOffset));
            _nextGroup++;
        }
    }

    /// <summary>The detector's sample index for chart time <paramref name="t"/>, heard (and played) at now + (t − chartTime).</summary>
    private long? SampleAt(long nowNs, double chartTime, double t) =>
        _detector.SampleAt(nowNs + (long)((t - chartTime) * 1e9));

    private void Apply(ChartData chart, in Verdict v)
    {
        if (Results is null || v.GroupId < 0 || v.GroupId >= chart.Groups.Length) return;
        var g = chart.Groups[v.GroupId];
        for (var i = g.First; i < g.First + g.Count; i++)
        {
            if (chart.GroupOfNote[i] != v.GroupId || chart.Track.Pitch(chart.Notes[i]) != v.Midi) continue;
            Results.State[i] = v.Hit ? NoteState.Hit : NoteState.Miss;
            Results.Timing[i] = (float)v.TimingError;
        }
        Judged++;
        if (v.Hit)
        {
            Hits++;
            Streak++;
            if (!double.IsNaN(v.TimingError))
            {
                // A running mean over about the last 20 hits.
                if (_timingCount < 20) _timingCount++;
                _timingSum += (v.TimingError - _timingSum) / _timingCount;
                MeanTiming = _timingSum;
            }
        }
        else Streak = 0;
    }

    private void Restart(ChartData chart, double chartTime, bool resetScore)
    {
        _detector.Clear();
        Results?.ResetFrom(chartTime);
        var i = 0;
        while (i < chart.Groups.Length && chart.Groups[i].Time < chartTime) i++;
        _nextGroup = i;
        _lastChartTime = double.NaN;
        if (resetScore) ResetScore();
    }

    public void ResetScore()
    {
        Judged = Hits = Streak = 0;
        _timingSum = 0;
        _timingCount = 0;
        MeanTiming = double.NaN;
    }

    private void Listen(int input, int rate, EngineStatus status)
    {
        StopListening();
        _tap = _engine.CreateTap(TapSpec.Of(65536, TapSource.Input(input)));
        if (_tap.IsNull) return;
        _tapInput = input;
        _rate = rate;
        // An input frame reaches the engine one block plus the capture latency after it was played (as calibrated).
        var inputDelayNs = (long)((status.Frames + Math.Max(0, status.CaptureLatencyFrames)) / status.SampleRate * 1e9);
        _detector.Start(_tap, rate, inputDelayNs);
        if (_chart is not null) Restart(_chart, _session.ChartTime, resetScore: false);
    }

    private void StopListening()
    {
        _detector.Stop();
        if (!_tap.IsNull) _engine.DestroyTap(_tap);
        _tap = default;
        _tapInput = -1;
    }

    public void Hide()
    {
        if (_detector.Running) StopListening();
        _wasPlaying = false;
        _lastChartTime = double.NaN;
    }

    public void Dispose() => StopListening();
}
