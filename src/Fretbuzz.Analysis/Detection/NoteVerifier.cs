namespace Fretbuzz.Analysis.Detection;

/// <summary>
/// Notes expected together, in input-stream samples: <see cref="Start"/> is the first string's expected onset,
/// <see cref="Last"/> the last one's (a strum spreads out; equal for a single note), <see cref="Next"/> the next
/// group's onset (the analysis window stops before it; <see cref="long.MaxValue"/> if none).
/// </summary>
public sealed record ExpectedGroup(long Id, long Start, long Last, long Next, int[] Midis);

/// <summary>The verdict on one expected note.</summary>
public readonly record struct Verdict(long GroupId, int Midi, bool Hit, NoteFeatures Features, int GroupSize);

/// <summary>
/// Score-informed note verification on a stream (M9, from S4). Push the input as it arrives and <see cref="Expect"/>
/// the chart's notes ahead of time; a group is judged once its analysis window is complete (about
/// <see cref="DecisionDelay"/> after its last string) and the verdicts come out of <see cref="Push"/>.
/// Single-threaded (an analysis thread); reuses its buffers.
/// </summary>
public sealed class NoteVerifier
{
    private const double WindowSeconds = 0.04644, MinWindowSeconds = 0.02322, FrameSeconds = 0.02322, FrameHopSeconds = 0.0029025;
    private readonly int _rate, _window, _minWindow, _frame, _frameHop;
    private readonly float[] _history;
    private readonly HarmonicSpectrum _spectrum;
    private readonly OnsetTracker _onsetTracker;
    private readonly long[] _onsets = new long[256];
    private int _onsetHead, _onsetCount;
    private readonly List<ExpectedGroup> _queue = [];
    private readonly double[] _after = new double[HarmonicSpectrum.Padded / 2], _before = new double[HarmonicSpectrum.Padded / 2];
    private readonly List<double[]> _frames = [];
    private readonly List<double> _frameFloors = [];
    private readonly float[] _segment = new float[HarmonicSpectrum.Padded];
    private readonly double[] _energies = new double[512];
    private readonly Action<long> _addOnset;
    private long _position;

    public NoteVerifier(int sampleRate, double historySeconds = 4)
    {
        _rate = sampleRate;
        _window = (int)Math.Round(WindowSeconds * sampleRate);
        _minWindow = (int)Math.Round(MinWindowSeconds * sampleRate);
        _frame = (int)Math.Round(FrameSeconds * sampleRate);
        _frameHop = (int)Math.Round(FrameHopSeconds * sampleRate);
        _history = new float[(int)(historySeconds * sampleRate)];
        _spectrum = new HarmonicSpectrum(sampleRate);
        _onsetTracker = new OnsetTracker(sampleRate);
        _addOnset = AddOnset;
    }

    public DetectionPreset Preset { get; set; } = DetectionPreset.Lenient;
    /// <summary>How long after a group's last string it's judged (the analysis window must have arrived).</summary>
    public double DecisionDelay { get; init; } = 0.08;
    /// <summary>Samples pushed so far: the index of the next sample.</summary>
    public long Position => _position;
    public int SampleRate => _rate;
    public int Pending => _queue.Count;

    /// <summary>Queues a group to verify (any order; groups whose window already passed the history are dropped).</summary>
    public void Expect(ExpectedGroup group)
    {
        var i = _queue.Count;
        while (i > 0 && _queue[i - 1].Last > group.Last) i--;
        _queue.Insert(i, group);
    }

    /// <summary>Forgets every queued group (seek, stop).</summary>
    public void Clear() => _queue.Clear();

    /// <summary>Appends the next input samples; judges every group that became complete, adding to <paramref name="verdicts"/>.</summary>
    public void Push(ReadOnlySpan<float> samples, List<Verdict> verdicts)
    {
        _onsetTracker.Push(samples, _addOnset);
        for (var i = 0; i < samples.Length; i++) _history[(_position + i) % _history.Length] = samples[i];
        _position += samples.Length;
        var delay = (long)(DecisionDelay * _rate);
        while (_queue.Count > 0 && _queue[0].Last + delay <= _position)
        {
            var group = _queue[0];
            _queue.RemoveAt(0);
            if (_position - group.Start + (long)(0.1 * _rate) > _history.Length) continue; // too old to judge
            Judge(group, verdicts);
        }
    }

    private void AddOnset(long index)
    {
        _onsets[(_onsetHead + _onsetCount) % _onsets.Length] = index;
        if (_onsetCount < _onsets.Length) _onsetCount++;
        else _onsetHead = (_onsetHead + 1) % _onsets.Length;
    }

    /// <summary>Copies stream samples [start, start + length) into <see cref="_segment"/> (zeros outside the history).</summary>
    private Span<float> Segment(long start, int length)
    {
        var span = _segment.AsSpan(0, length);
        for (var i = 0; i < length; i++)
        {
            var j = start + i;
            span[i] = j >= 0 && j < _position && _position - j <= _history.Length ? _history[j % _history.Length] : 0;
        }
        return span;
    }

    private void Judge(ExpectedGroup g, List<Verdict> verdicts)
    {
        var set = g.Midis;
        var thresholds = Preset.For(set.Length);
        // After the attack (until the next expected onset), and the same length just before the onset.
        var start = g.Last + (long)(0.015 * _rate);
        var end = Math.Min(start + _window, g.Next - (long)(0.005 * _rate));
        var length = (int)Math.Max(_minWindow, end - start);
        _spectrum.Transform(Segment(start, length), _after);
        var floor = _spectrum.Floor(_after);
        _spectrum.Transform(Segment(g.Start - (long)(0.005 * _rate) - length, length), _before);
        // Short frames from 50 ms before the onset to 50 ms after the last string, for the strike.
        var frames = 0;
        double frameFloor = 0;
        for (var x = g.Start - (long)(0.05 * _rate); x <= g.Last + (long)(0.05 * _rate) && frames < _energies.Length; x += _frameHop, frames++)
        {
            if (_frames.Count <= frames) { _frames.Add(new double[HarmonicSpectrum.Padded / 2]); _frameFloors.Add(0); }
            _spectrum.Transform(Segment(x - _frame / 2, _frame), _frames[frames]);
            _frameFloors[frames] = _spectrum.Floor(_frames[frames]);
            frameFloor = Math.Max(frameFloor, _frameFloors[frames]);
        }
        // The nearest detected onset, signed, in seconds.
        var onset = double.MaxValue;
        for (var k = 0; k < _onsetCount; k++)
        {
            var d = (_onsets[(_onsetHead + k) % _onsets.Length] - g.Start) / (double)_rate;
            if (Math.Abs(d) < Math.Abs(onset)) onset = d;
        }

        foreach (var midi in set)
        {
            var salience = _spectrum.Salience(_after, midi, floor, set);
            double neighbor = 0;
            for (var d = -2; d <= 2; d++)
                if (d != 0 && Array.IndexOf(set, midi + d) < 0)
                    neighbor = Math.Max(neighbor, _spectrum.Salience(_after, midi + d, floor, set));
            var before = _spectrum.Salience(_before, midi, floor, set);
            double strike = 0;
            for (var i = 0; i < frames; i++)
            {
                _energies[i] = _spectrum.Energy(_frames[i], midi, frameFloor, set);
                if (i >= 4) strike = Math.Max(strike, _energies[i] - Math.Min(Math.Min(_energies[i - 4], _energies[i - 3]), _energies[i - 2]));
            }
            var features = new NoteFeatures(onset, salience, neighbor, before, strike);
            verdicts.Add(new Verdict(g.Id, midi, thresholds.Accept(features), features, set.Length));
        }
    }
}
