using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Charts;
using Fretbuzz.Formats.Wav;

namespace Fretbuzz.Play;

/// <summary>What listening to a player's instrument depends on (the app's settings implement it). Read every frame: no allocation.</summary>
public interface IAudioJudgeSettings
{
    /// <summary>The engine input the instrument is on; −1 when there is none.</summary>
    int Input { get; }
    Strictness Strictness { get; }
    /// <summary>The input's measured noise floor (RMS; 0: estimated from the stream).</summary>
    double NoiseRms { get; }
    /// <summary>How far the instrument sits from its tuning, as calibrated (cents).</summary>
    double TuningOffsetCents { get; }
}

/// <summary>
/// The judge of an instrument that is listened to (M9): a tap on the player's engine input and a
/// <see cref="LiveDetector"/> on it. Chart groups become what the detector expects, timed in the input's samples
/// (the calibrated input delay: one block plus the capture latency); a take is the input as a mono WAV.
/// </summary>
public sealed class AudioNoteJudge(IEngineStreams engine, Func<EngineStatus> status, IAudioJudgeSettings settings) : INoteJudge, ITakeSource
{
    private readonly LiveDetector _detector = new();
    private EngineTap? _tap;
    private int _tapInput = -1, _rate;
    private double _tuningOffset;
    private Chart? _followed;
    private FollowNote[]? _followNotes;
    private readonly List<(double Chart, long Sample)> _anchors = [];
    private bool _take;

    public bool Available => settings.Input >= 0;
    public bool Listening => _detector.Running;

    public bool Update()
    {
        var listening = _detector.Running && settings.Input == _tapInput && (int)status().SampleRate == _rate;
        if (listening) TakeSettings();
        return listening;
    }

    private void TakeSettings()
    {
        _detector.Strictness = settings.Strictness;
        _detector.NoiseFloor = settings.NoiseRms;
        _tuningOffset = settings.TuningOffsetCents;
    }

    public bool Start()
    {
        Stop();
        var now = status();
        var input = settings.Input;
        if (input < 0) return false;
        _tap = engine.OpenTap(TapSpec.Of(65536, TapSource.Input(input)));
        if (_tap is null) return false;
        _tapInput = input;
        _rate = (int)now.SampleRate;
        // An input frame reaches the engine one block plus the capture latency after it was played (as calibrated).
        var inputDelayNs = (long)((now.Frames + Math.Max(0, now.CaptureLatencyFrames)) / now.SampleRate * 1e9);
        _detector.Start(_tap.Ring, _rate, inputDelayNs);
        TakeSettings();
        return true;
    }

    public void Stop()
    {
        _detector.Stop();
        _tap?.Dispose();
        _tap = null;
        _tapInput = -1;
    }

    public void Clear() => _detector.Clear();

    public bool Places(long atNs) => _detector.SampleAt(atNs) is not null;

    public bool ExpectGroup(Chart chart, int group, long atNs, long nextNs)
    {
        if (_detector.SampleAt(atNs) is not { } start) return false;
        var next = nextNs == long.MaxValue ? long.MaxValue : _detector.SampleAt(nextNs) ?? long.MaxValue;
        _detector.Expect(Expected(chart, group, start, next, Cents(chart)));
        return true;
    }

    public bool ExpectHold(Chart chart, int hold, long atNs)
    {
        if (_detector.SampleAt(atNs) is not { } at) return false;
        var h = chart.Holds[hold];
        _detector.Expect(new ExpectedHold(hold, h.Group, at, h.Midi, h.Others, Cents(chart)));
        return true;
    }

    public void Follow(Chart chart, int from, int to)
    {
        if (!ReferenceEquals(chart, _followed) || _followNotes is null || _followNotes.Length != chart.Groups.Length)
            (_followed, _followNotes) = (chart, FollowNotes(chart));
        _detector.Follow(_followNotes, from, to, Cents(chart));
    }

    public bool TryTake(out NoteVerdict verdict)
    {
        if (!_detector.TryTake(out var v)) { verdict = default; return false; }
        verdict = new NoteVerdict(v.Kind == VerdictKind.Hold ? NoteVerdictKind.Hold : NoteVerdictKind.Attack, (int)v.GroupId, v.Midi, v.Hit, v.TimingError, v.GroupSize, v.Attack);
        return true;
    }

    /// <summary>The part's own offset and the instrument's, as calibrated.</summary>
    private double Cents(Chart chart) => chart.Part.CentOffset + _tuningOffset;

    /// <summary>What the detector expects of group <paramref name="group"/>: its pitches (or an onset for dead notes) between two input samples.</summary>
    public static ExpectedGroup Expected(Chart chart, int group, long start, long next, double cents)
    {
        var g = chart.Groups[group];
        return new ExpectedGroup(group, start, start, next, g.Midis, cents, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch);
    }

    /// <summary>Every group as the detector follows it (<see cref="NoteVerifier.Follow"/>): pitches and how far its bends reach.</summary>
    public static FollowNote[] FollowNotes(Chart chart) =>
        [.. chart.Groups.Select((g, k) => DetectionPlan.BendRange(chart, k) is var (low, high)
            ? new FollowNote(k, g.Midis, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch) { BendLow = low, BendHigh = high } : default)];

    public bool StartTake(string path)
    {
        if (!_detector.Running) return false;
        _take = true;
        _anchors.Clear();
        _detector.StartRecording(rate =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            return new WavWriter(path, 1, rate);
        });
        return true;
    }

    public bool Anchor(double chartTime, long nowNs)
    {
        if (!_take || _detector.SampleAt(nowNs) is not { } sample) return false;
        _anchors.Add((chartTime, sample));
        return true;
    }

    public JudgeTake? StopTake()
    {
        if (!_take) return null;
        _take = false;
        var recordingBase = _detector.RecordingBase;
        _detector.StopRecording();
        if (recordingBase < 0) return null;
        return new JudgeTake(_rate, settings.Strictness.ToString(), _tuningOffset, _detector.NoiseFloor, [.. _anchors.Select(a => (a.Chart, a.Sample - recordingBase))]);
    }

    public void Dispose() => Stop();
}
