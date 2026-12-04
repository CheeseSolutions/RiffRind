using Fretbuzz.Play.Playback;
using Fretbuzz.Synth;
using Fretbuzz.Play;
using Fretbuzz.Analysis.Timing;
using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore;

public enum LatencyTest
{
    None,
    /// <summary>Clicks play; the player strums (or presses a key) on each: how late the song is heard.</summary>
    Audio,
    /// <summary>Silent; the player strums when a block reaches the line: how late a frame is seen.</summary>
    Video,
    /// <summary>Clicks and blocks together with the measured offsets, to see and hear that they agree.</summary>
    Check,
}

/// <summary>What a finished test measured: the offset saved for this output, and how much the taps varied.</summary>
public readonly record struct LatencyResult(LatencyTest Test, double Ms, double SpreadMs)
{
    /// <summary>The taps varied a lot: worth another try.</summary>
    public bool Unsteady => SpreadMs > 25;
}

public enum LatencyFailure { None, NoSongStream, ClicksEnded }

/// <summary>
/// Measures the A/V offsets of the current output (M8): how late the song is heard and how late a frame is seen.
/// The player taps along with a pulse, by strumming the guitar (timed from the input's audio) or with a key (timed
/// by the caller, <see cref="KeyTap"/>). Both tests must use the same way of tapping: its own delay then cancels
/// out of the views' sync. The result goes into the machine settings. No screen: a panel or a setup step draws it.
/// One thread (the UI's).
/// </summary>
public sealed class LatencyCalibration : IDisposable
{
    /// <summary>Seconds between pulses, and to the first one.</summary>
    public const double Period = 0.6, First = 1.0;
    /// <summary>Taps a test needs.</summary>
    public const int Taps = 16;

    private readonly EngineSession _engine;
    private readonly SettingsStore _settings;
    private readonly SongSession _session;
    private readonly List<long> _onsets = [], _times = [];
    private readonly float[] _buffer = new float[8192];
    private TapAligner? _aligner;
    private SongPlayer? _clicks;
    private long _videoStartNs, _lastTapNs;
    private EngineTap? _tap;
    private OnsetDetector? _detector;

    public LatencyCalibration(EngineSession engine, SettingsStore settings, SongSession session)
    {
        _engine = engine;
        _settings = settings;
        _session = session;
        engine.Stopping += _ => { if (Test != LatencyTest.None) Stop(); }; // the tap and the clicks go with the stream
    }

    /// <summary>The test that is running.</summary>
    public LatencyTest Test { get; private set; }
    /// <summary>Taps counted so far (of <see cref="Taps"/>).</summary>
    public int Count => _aligner?.Count ?? 0;
    /// <summary>What the last finished test measured.</summary>
    public LatencyResult? Result { get; private set; }
    public LatencyFailure Failure { get; private set; }
    /// <summary>Seconds since the last tap (for a light that shows a tap was heard).</summary>
    public double LastTapAgo => (Monotonic.NowNs() - _lastTapNs) / 1e9;
    /// <summary>Taps come from the guitar (the active player's choice), not from a key.</summary>
    public bool WithGuitar => _settings.Machine.CalibrateWithGuitar && Seat < _settings.Roster.Seats.Count;
    /// <summary>The seat whose guitar is strummed.</summary>
    public int Seat { get; set; }

    /// <summary>
    /// Where the running test is on its pulse grid, in seconds: pulses are at multiples of <see cref="Period"/>.
    /// The video test runs on the monotonic clock; the check on what is heard, drawn ahead by the video offset.
    /// </summary>
    public double PulseTime => Test switch
    {
        LatencyTest.Video => (Monotonic.NowNs() - _videoStartNs) / 1e9,
        LatencyTest.Check or LatencyTest.Audio when _clicks is not null => _clicks.Position(Monotonic.NowNs(), _session.OutputLatency) - First + _session.VideoLatency,
        _ => 0,
    };

    public void Start(LatencyTest test)
    {
        Stop();
        Result = null;
        Failure = LatencyFailure.None;
        if (test == LatencyTest.None) return;
        _onsets.Clear();
        var machine = _settings.Machine;
        // The guitar must not be heard: the player would line up its sound with the click instead of the strum.
        for (var k = 0; k < _settings.Roster.Seats.Count; k++) _engine.Engine.SetParam(ParamId.InputGainDb, _settings.Roster.Seats[k].Index, -150);
        if (WithGuitar)
        {
            _tap = _engine.Engine.OpenTap(TapSpec.Of(65536, TapSource.Input(Seat)));
            // One strum, one onset: pulses are 0.6 s apart, so a long refractory costs nothing.
            _detector = new OnsetDetector((int)_engine.Status.SampleRate) { Refractory = 0.3 };
        }
        if (test is LatencyTest.Audio or LatencyTest.Check)
        {
            var seconds = test == LatencyTest.Check ? 120 : First + Period * (Taps + 12);
            _clicks = _session.StartClicks(() => new ClickTrack(First, Period, seconds), seconds);
            if (_clicks is null)
            {
                Stop();
                Failure = LatencyFailure.NoSongStream;
                return;
            }
            _clicks.Play();
        }
        if (test == LatencyTest.Video) _videoStartNs = Monotonic.NowNs() + (long)(First * 1e9);
        _aligner = new TapAligner(test == LatencyTest.Video ? 0 : First, Period, skipPulses: 4);
        Test = test;
    }

    /// <summary>Ends the running test without a result and gives the inputs their gain back.</summary>
    public void Stop()
    {
        var machine = _settings.Machine;
        if (Test != LatencyTest.None || _tap is not null || _clicks is not null)
            for (var k = 0; k < _settings.Roster.Seats.Count; k++) _engine.Engine.SetParam(ParamId.InputGainDb, _settings.Roster.Seats[k].Index, _settings.Roster.Seats[k].Gear.Audio.GainDb);
        _tap?.Dispose();
        _tap = null;
        _detector = null;
        if (_clicks is not null) _session.EndClicks();
        _clicks = null;
        _aligner = null;
        Test = LatencyTest.None;
    }

    /// <summary>A key was pressed at <paramref name="monotonicNs"/>: a tap, when the player taps with a key.</summary>
    public void KeyTap(long monotonicNs)
    {
        if (!WithGuitar) Tap(monotonicNs);
    }

    /// <summary>Every frame while a test runs: collects the strums since the last call and finishes the test when it has enough.</summary>
    public void Update()
    {
        if (Test == LatencyTest.None) return;
        if (_tap?.Ring is { } tap && _detector is not null)
        {
            ref readonly var status = ref _engine.Status;
            // An input frame reaches the engine one block plus the capture latency after it was played.
            var inputDelayNs = (long)((status.Frames + Math.Max(0, status.CaptureLatencyFrames)) / status.SampleRate * 1e9);
            _times.Clear();
            _onsets.Clear();
            while (true)
            {
                var first = tap.ReadPosition;
                var n = tap.Read(_buffer);
                if (n == 0) break;
                var found = _onsets.Count;
                _detector.Process(_buffer.AsSpan(0, n), first, _onsets);
                var time = tap.ReadTime();
                for (var i = found; i < _onsets.Count; i++) _times.Add(time.TimeOf(_onsets[i]) - inputDelayNs);
            }
            foreach (var t in _times) Tap(t);
        }
        if (_aligner is { Count: >= Taps } a && Test != LatencyTest.Check) Finish(a);
        else if (Test == LatencyTest.Audio && _clicks is { Ended: true })
        {
            Stop();
            Failure = LatencyFailure.ClicksEnded;
        }
    }

    private void Tap(long ns)
    {
        _lastTapNs = ns;
        if (_aligner is null) return;
        switch (Test)
        {
            case LatencyTest.Audio:
                // Where the song clock (with only the reported latency) says the listener is at the tap.
                _aligner.Add(_clicks!.Position(ns, _session.ReportedLatency));
                break;
            case LatencyTest.Video:
                _aligner.Add((ns - _videoStartNs) / 1e9);
                break;
        }
    }

    private void Finish(TapAligner a)
    {
        var machine = _settings.Machine;
        var av = machine.CurrentAv;
        var ms = (float)(a.Offset * 1000);
        var by = WithGuitar ? OffsetSource.Guitar : OffsetSource.KeyPress;
        var test = Test;
        var result = new LatencyResult(test, ms, a.Spread * 1000);
        _settings.Set(machine.WithAv(test == LatencyTest.Audio ? av with { AudioMs = ms, MeasuredBy = by } : av with { VideoMs = ms, MeasuredBy = by }));
        Stop();
        Result = result;
    }

    public void Dispose() => Stop();
}
