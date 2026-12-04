namespace Fretbuzz.Dsp.Spectral;

/// <summary>The windows a frame is weighted with before its spectrum is taken. One place for the formula; which of the
/// two forms a caller uses is part of what it measured its thresholds with.</summary>
public static class Window
{
    /// <summary>Hann, periodic: sample <paramref name="i"/> of <paramref name="length"/>, the form for frames that
    /// overlap and add up (the window after the last sample would be 0 again).</summary>
    public static double Hann(int i, int length) => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / length);

    /// <summary>Hann, symmetric: 0 at the first and at the last sample, for a frame analysed by itself.</summary>
    public static double HannSymmetric(int i, int length) => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (length - 1));
}
