using Fretbuzz.Music;

namespace Fretbuzz.Analysis.Detection;

/// <summary>What <see cref="PluckAnalyzer.Analyze"/> heard: the expected note (with its sample), or something else.</summary>
public readonly record struct PluckResult(bool Matches, double HeardMidi, PluckSample Sample);

/// <summary>
/// Measures one calibration pluck (M9 stage 3): the fundamental (MPM, refined on the spectrum), its deviation from
/// the expected note, level, peak and partial profile. Not real-time: the calibration's UI thread calls it once
/// per pluck with the samples after the attack.
/// </summary>
public sealed class PluckAnalyzer(int sampleRate)
{
    private readonly PitchDetector _pitch = new();
    private readonly HarmonicSpectrum _spectrum = new(sampleRate);
    private readonly double[] _magnitudes = new double[HarmonicSpectrum.Padded / 2];

    /// <summary>Samples needed from the attack on (~0.45 s).</summary>
    public int Length => (int)(0.05 * sampleRate) + _pitch.RefineWindow;

    /// <param name="samples">At least <see cref="Length"/> samples starting at the attack.</param>
    public PluckResult Analyze(ReadOnlySpan<float> samples, int stringIndex, int fret, int expectedMidi)
    {
        if (samples.Length < Length) throw new ArgumentException($"Need {Length} samples.", nameof(samples));
        double peak = 0, sum = 0;
        var levelLength = Math.Min(samples.Length, (int)(0.3 * sampleRate));
        for (var i = 0; i < samples.Length; i++) peak = Math.Max(peak, Math.Abs(samples[i]));
        for (var i = 0; i < levelLength; i++) sum += samples[i] * (double)samples[i];
        var sample = new PluckSample
        {
            String = stringIndex,
            Fret = fret,
            Midi = expectedMidi,
            LevelDb = 10 * Math.Log10(Math.Max(1e-24, sum / levelLength)),
            PeakDb = 20 * Math.Log10(Math.Max(1e-12, peak)),
        };

        // Pitch: past the attack, over the refine window.
        var body = samples.Slice((int)(0.05 * sampleRate), _pitch.RefineWindow);
        var coarse = _pitch.Detect(body[..Math.Min(body.Length, _pitch.Window * 2)][^_pitch.Window..], sampleRate);
        var expectedHz = HarmonicSpectrum.Hz(expectedMidi);
        double heardHz;
        if (coarse.IsValid && Math.Abs(Notes.Midi(coarse.Frequency) - expectedMidi) < 0.7) heardHz = _pitch.RefineFundamental(body, sampleRate, coarse.Frequency);
        else if (coarse.IsValid && IsOctaveOf(Notes.Midi(coarse.Frequency), expectedMidi))
            heardHz = _pitch.RefineFundamental(body, sampleRate, expectedHz);   // MPM picked an octave: measure where the note should be
        else heardHz = coarse.Frequency;
        var heardMidi = heardHz > 0 ? Notes.Midi(heardHz) : double.NaN;
        var matches = heardHz > 0 && Math.Abs(heardMidi - expectedMidi) < 0.7;
        sample.Cents = matches ? (heardMidi - expectedMidi) * 100 : double.NaN;
        sample.Partials = matches ? Partials(samples[(int)(0.03 * sampleRate)..], heardHz) : [];
        return new PluckResult(matches, heardMidi, sample);
    }

    private static bool IsOctaveOf(double heard, int expected)
    {
        var d = Math.Abs(heard - expected);
        return d > 6 && Math.Abs(d - 12 * Math.Round(d / 12)) < 0.7;
    }

    /// <summary>Partials 1–12 of <paramref name="f0"/> (strongest bin within ±40 cents of h·f0, inharmonicity allowed) in dB relative to the strongest.</summary>
    private double[] Partials(ReadOnlySpan<float> samples, double f0)
    {
        var length = Math.Min(samples.Length, 4096);
        _spectrum.Transform(samples[..length], _magnitudes);
        var result = new double[12];
        var max = double.MinValue;
        for (var h = 1; h <= 12; h++)
        {
            var f = h * f0;
            if (f >= sampleRate / 2.0 - 100) { result[h - 1] = double.NaN; continue; }
            var lo = (int)(f * Math.Pow(2, -40 / 1200.0) / _spectrum.BinHz);
            var hi = (int)Math.Ceiling(f * Math.Pow(2, 60 / 1200.0) / _spectrum.BinHz);   // stiff strings run sharp
            double p = 0;
            for (var k = Math.Max(1, lo); k <= hi && k < _magnitudes.Length; k++) p = Math.Max(p, _magnitudes[k]);
            result[h - 1] = 20 * Math.Log10(Math.Max(1e-12, p));
            max = Math.Max(max, result[h - 1]);
        }
        for (var h = 0; h < 12; h++) result[h] = double.IsNaN(result[h]) ? -120 : result[h] - max;
        return result;
    }
}
