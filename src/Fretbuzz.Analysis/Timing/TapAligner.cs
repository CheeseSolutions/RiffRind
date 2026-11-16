namespace Fretbuzz.Analysis.Timing;

/// <summary>
/// Latency calibration math: taps against a regular pulse. Each tap is matched to the nearest pulse; the
/// median error is the offset (robust against a few missed taps; only a pulse's first tap counts), the median absolute deviation
/// how steady the player was.
/// </summary>
public sealed class TapAligner(double firstPulse, double period, int skipPulses = 2)
{
    private readonly List<double> _errors = [];
    private double _lastPulse = double.NegativeInfinity;

    public IReadOnlyList<double> Errors => _errors;
    public int Count => _errors.Count;

    /// <summary>Adds a tap at <paramref name="time"/> (same clock as the pulses). Returns false when ignored.</summary>
    public bool Add(double time)
    {
        var k = Math.Round((time - firstPulse) / period);
        if (k < skipPulses) return false;                     // the first pulses are for finding the beat
        var error = time - (firstPulse + k * period);
        if (Math.Abs(error) > period * 0.4) return false;      // between pulses: not an attempt at one
        if (k == _lastPulse) return false;                     // one tap per pulse (a double strum or bounce counts once)
        _lastPulse = k;
        _errors.Add(error);
        return true;
    }

    public double Offset => Median(_errors);

    /// <summary>Median absolute deviation from <see cref="Offset"/> (seconds).</summary>
    public double Spread
    {
        get
        {
            if (_errors.Count == 0) return 0;
            var offset = Offset;
            return Median(_errors.Select(e => Math.Abs(e - offset)).ToList());
        }
    }

    private static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
