namespace Fretbuzz.Analysis.Timing;

/// <summary>
/// Finds strums/picks in a mono DI signal (calibration taps; not the note detector of M9). An onset is the first
/// sample of the high-passed signal that jumps well above both its recent average level (~30 ms, so a re-strum
/// over a ringing chord counts) and the noise floor. For analysis/UI threads.
/// </summary>
public sealed class OnsetDetector
{
    private readonly float _rate;
    private float _hpX, _hpY, _recent, _floor = 1e-3f;
    private long _lastOnset = long.MinValue / 2;

    /// <summary>Absolute level an onset must reach (full scale 1.0).</summary>
    public float MinimumLevel { get; init; } = 0.03f;
    /// <summary>How far above the noise floor an onset must be.</summary>
    public float FloorRatio { get; init; } = 8f;
    /// <summary>How far above the recent average level (a steady tone's peaks are ~1.6×).</summary>
    public float JumpRatio { get; init; } = 3f;
    /// <summary>The shortest gap between onsets (seconds).</summary>
    public double Refractory { get; init; } = 0.1;

    public OnsetDetector(int sampleRate) => _rate = sampleRate;

    /// <summary>
    /// Feeds <paramref name="samples"/>, the first being sample <paramref name="firstIndex"/> of the stream, and
    /// adds onset sample indices to <paramref name="onsets"/>.
    /// </summary>
    public void Process(ReadOnlySpan<float> samples, long firstIndex, List<long> onsets)
    {
        var hp = 1f - 2f * MathF.PI * 70f / _rate;             // ~70 Hz one-pole high-pass: no DC or hum
        var recent = 1f - MathF.Exp(-1f / (0.03f * _rate));     // ~30 ms average of the rectified signal
        var floorUp = 1f - MathF.Exp(-1f / (2f * _rate));       // the floor rises slowly (a held chord isn't noise)…
        var floorDown = 1f - MathF.Exp(-1f / (0.05f * _rate));  // …and falls quickly
        var refractory = (long)(Refractory * _rate);
        for (var i = 0; i < samples.Length; i++)
        {
            var x = samples[i];
            _hpY = hp * (_hpY + x - _hpX);
            _hpX = x;
            var a = MathF.Abs(_hpY);
            var index = firstIndex + i;
            if (a > MinimumLevel && a > _floor * FloorRatio && a > _recent * JumpRatio && index - _lastOnset >= refractory)
            {
                onsets.Add(index);
                _lastOnset = index;
            }
            _recent += (a - _recent) * recent;
            _floor += (_recent - _floor) * (_recent < _floor ? floorDown : floorUp);
            if (_floor < 1e-5f) _floor = 1e-5f;
        }
    }
}
