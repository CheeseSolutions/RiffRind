using System.Text.Json.Serialization;

namespace Fretbuzz.Analysis.Detection;

/// <summary>
/// What one calibration pluck measured. <see cref="Cents"/>: the fundamental's deviation from the expected pitch
/// (A440). <see cref="Partials"/>: partials 1–12 in dB relative to the strongest (string ID, stage 5).
/// Settable: stored in the settings JSON.
/// </summary>
public sealed record PluckSample
{
    public int String { get; set; }
    public int Fret { get; set; }
    public int Midi { get; set; }
    public double Cents { get; set; }
    /// <summary>RMS of the first 0.3 s after the attack, dBFS.</summary>
    public double LevelDb { get; set; }
    /// <summary>The highest sample, dBFS.</summary>
    public double PeakDb { get; set; }
    public double[] Partials { get; set; } = [];
}

/// <summary>
/// A player's guitar as calibrated for note detection (M9 stage 3): the input's noise floor, how each string sits
/// against its tuning, and the plucks themselves. Settable: stored in the settings JSON.
/// </summary>
public sealed record GuitarProfile
{
    public string Name { get; set; } = "My guitar";
    /// <summary>The input it was measured on (settings index) and the tuning's open strings (MIDI, lowest first).</summary>
    public int Input { get; set; }
    public int[] Tuning { get; set; } = [];
    /// <summary>RMS of the input while the strings were muted (linear).</summary>
    public double NoiseRms { get; set; }
    public List<PluckSample> Plucks { get; set; } = [];
    public DateTime Measured { get; set; }

    /// <summary>The whole guitar's offset from the tuning (cents): the median over the open strings, 0 if none.</summary>
    [JsonIgnore]
    public double TuningOffsetCents
    {
        get
        {
            var c = Plucks.Where(p => p.Fret == 0).Select(p => p.Cents).Order().ToArray();
            return c.Length == 0 ? 0 : c.Length % 2 == 1 ? c[c.Length / 2] : (c[c.Length / 2 - 1] + c[c.Length / 2]) / 2;
        }
    }

    /// <summary>How far above the noise floor a typical pluck is (dB; median), NaN without both.</summary>
    [JsonIgnore]
    public double SignalToNoiseDb
    {
        get
        {
            if (NoiseRms <= 0 || Plucks.Count == 0) return double.NaN;
            var l = Plucks.Select(p => p.LevelDb).Order().ToArray();
            return l[l.Length / 2] - 20 * Math.Log10(NoiseRms);
        }
    }
}
