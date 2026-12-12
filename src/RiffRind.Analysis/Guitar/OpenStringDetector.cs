using RiffRind.Analysis.Detection;
using RiffRind.Analysis.Timing;

namespace RiffRind.Analysis.Guitar;

/// <summary>What <see cref="OpenStringDetector"/> made of one pluck (for tuning its thresholds on recordings).</summary>
/// <param name="Sample">The onset, as a sample of the stream.</param>
/// <param name="String">The open string it took the pluck for (0 = lowest), or -1.</param>
/// <param name="Salience">That string's harmonic salience after the onset (the best one when no string was accepted).</param>
/// <param name="Rise">How much the salience rose over the onset.</param>
/// <param name="Odd">The salience of its odd partials alone (missing when the note is fretted an octave up).</param>
/// <param name="Margin">How far it is above the strongest other pitch (by the partials the string doesn't explain).</param>
public readonly record struct OpenStringReading(long Sample, int String, double Salience, double Rise, double Odd, double Margin);

/// <summary>
/// Hears which open string was plucked, so the guitar can press buttons (ADR 0013). After each onset it compares
/// the harmonic salience of every open string's pitch just after the onset with just before it (the same
/// measure as note detection, S4) and accepts the string that is clearly there, newly, and alone: a chord, a
/// fretted note between the open pitches or a noise names no string. A fretted note at an open string's pitch
/// can't be told from the open string. For an analysis or UI thread; nothing allocates after construction.
/// </summary>
public sealed class OpenStringDetector
{
    private const int History = 32768;
    private readonly int _rate, _window, _skip, _gap;
    private readonly int[] _strings;
    private readonly OnsetDetector _onsets;
    private readonly HarmonicSpectrum _spectrum;
    private readonly float[] _history = new float[History];
    private readonly float[] _frame;
    private readonly double[] _before = new double[HarmonicSpectrum.Padded / 2], _after = new double[HarmonicSpectrum.Padded / 2];
    private readonly double[] _salience;
    private readonly int _low, _high;
    private readonly List<long> _found = [];
    private long _written, _pending = -1, _lastOnset;
    private int _lastString = -1;

    /// <summary>The salience a string needs after the onset.</summary>
    public double MinSalience { get; init; } = 6.0;
    /// <summary>
    /// How much its salience must have risen over the onset: a string that only rings on isn't a new pluck. Small,
    /// because a quick second press on a string that still rings raises it little.
    /// </summary>
    public double MinRise { get; init; } = 0.1;
    /// <summary>The shortest time between two presses of the same string (seconds): a low string's own ringing can look like a second onset.</summary>
    public double SameStringGap { get; init; } = 0.25;
    /// <summary>The salience its odd partials need (the note an octave up has none of them).</summary>
    public double MinOdd { get; init; } = 5.5;
    /// <summary>How far it must be above every other pitch (a chord or another note has no clear winner).</summary>
    public double MinMargin { get; init; } = 2.0;
    /// <summary>How far the instrument is from the tuning, in cents (the calibrated guitar's offset).</summary>
    public double Cents { get; set; }
    /// <summary>The last pluck, accepted or not.</summary>
    public OpenStringReading Last { get; private set; }

    /// <param name="openStrings">The open strings as MIDI notes, lowest first.</param>
    public OpenStringDetector(int sampleRate, ReadOnlySpan<int> openStrings)
    {
        _rate = sampleRate;
        _strings = openStrings.ToArray();
        // As note detection: 46 ms, or ten periods of the lowest string, as far as one spectrum holds.
        var lowest = _strings.Length > 0 ? Music.Notes.Frequency(_strings.Min()) : 82;
        _window = Math.Clamp((int)(HarmonicSpectrum.WindowPeriods * sampleRate / lowest), (int)(0.046 * sampleRate), HarmonicSpectrum.Padded);
        _skip = (int)(0.005 * sampleRate);  // the pick's own noise
        _gap = (int)(0.010 * sampleRate);   // "before" ends clear of the attack
        _frame = new float[_window];
        _salience = new double[_strings.Length];
        _low = (_strings.Length > 0 ? _strings.Min() : 40) - 2;
        _high = (_strings.Length > 0 ? _strings.Max() : 64) + 14;
        _spectrum = new HarmonicSpectrum(sampleRate);
        // One pluck at a time: the next onset can't come before this one has been looked at.
        _onsets = new OnsetDetector(sampleRate) { Refractory = (_window + _skip) / (double)sampleRate + 0.02 };
    }

    /// <summary>Seconds from a pluck to its report.</summary>
    public double Latency => (_window + _skip) / (double)_rate;

    /// <summary>Feeds the next samples of the input; strings heard plucked open are added to <paramref name="plucked"/>.</summary>
    public void Process(ReadOnlySpan<float> samples, List<int> plucked)
    {
        while (samples.Length > 0)
        {
            // In pieces, so a pending pluck is looked at as soon as its window is in.
            var take = Math.Min(samples.Length, 256);
            var piece = samples[..take];
            _found.Clear();
            _onsets.Process(piece, _written, _found);
            if (_found.Count > 0) _pending = _found[0];
            for (var i = 0; i < take; i++) _history[(int)((_written + i) % History)] = piece[i];
            _written += take;
            samples = samples[take..];
            if (_pending >= 0 && _written >= _pending + _skip + _window)
            {
                var s = Evaluate(_pending);
                if (s >= 0) plucked.Add(s);
                _pending = -1;
            }
        }
    }

    private void Read(long from, Span<float> into)
    {
        for (var i = 0; i < into.Length; i++)
        {
            var at = from + i;
            into[i] = at < 0 || at < _written - History ? 0 : _history[(int)(at % History)];
        }
    }

    private int Evaluate(long onset)
    {
        Read(onset + _skip, _frame);
        _spectrum.Transform(_frame, _after);
        Read(onset - _gap - _window, _frame);
        _spectrum.Transform(_frame, _before);
        // The noise floor, but never more than 90 dB under the strongest partial: on a noiseless input the window's
        // own side lobes would otherwise count as pitches.
        var strongest = 0.0;
        foreach (var m in _after) strongest = Math.Max(strongest, m);
        var floor = Math.Max(_spectrum.Floor(_after), strongest * 3e-5);

        var best = -1;
        for (var s = 0; s < _strings.Length; s++)
        {
            _salience[s] = _spectrum.Salience(_after, _strings[s], floor, cents: Cents);
            if (best < 0 || _salience[s] > _salience[best]) best = s;
        }
        if (best < 0) return -1;
        // A low string sounds every partial of the same note an octave or two up, so that higher string scores as
        // well as it does: of two strings a whole number of octaves apart, the lower one that is there is the one.
        for (var s = 0; s < _strings.Length; s++)
        {
            if (_strings[s] < _strings[best] && (_strings[best] - _strings[s]) % 12 == 0 && _salience[s] >= MinSalience && _salience[s] >= 0.6 * _salience[best])
                best = s;
        }

        var midi = _strings[best];
        Span<int> one = [midi];
        var rise = _salience[best] - _spectrum.Salience(_before, midi, floor, cents: Cents);
        // The same note fretted an octave up has the string's even partials only: the odd ones must be there.
        Span<int> octave = [midi + 12];
        var odd = _spectrum.Salience(_after, midi, floor, octave, cents: Cents);
        // Nothing else may sound: any other pitch counts by the partials the string doesn't explain (a chord on the
        // open string, a fretted note, another string ringing on).
        var foreign = 0.0;
        for (var p = _low; p <= _high; p++)
        {
            if (p == midi || Explained(p - midi)) continue;
            foreign = Math.Max(foreign, _spectrum.Salience(_after, p, floor, one, cents: Cents));
        }
        var margin = _salience[best] - foreign;
        var accepted = _salience[best] >= MinSalience && rise >= MinRise && odd >= MinOdd && margin >= MinMargin
            && (best != _lastString || onset - _lastOnset >= SameStringGap * _rate);
        if (accepted) (_lastString, _lastOnset) = (best, onset);
        Last = new OpenStringReading(onset, accepted ? best : -1, _salience[best], rise, odd, margin);
        return accepted ? best : -1;
    }

    /// <summary>Whether a pitch <paramref name="semitones"/> above the string is one of the string's own partials (2nd to 10th).</summary>
    private static bool Explained(int semitones) => semitones is 12 or 19 or 24 or 28 or 31 or 34 or 36 or 38 or 40;
}
