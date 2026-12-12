namespace RiffRind.Music;

/// <summary>
/// Finds the key that a set of notes is in: how long each pitch class sounds, compared (correlation) with the
/// Krumhansl–Kessler key profiles of all 24 keys.
/// </summary>
public static class KeyFinder
{
    private static readonly double[] MajorProfile = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];
    private static readonly double[] MinorProfile = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    /// <summary>How well <paramref name="weights"/> (12 pitch classes, from C) fit <paramref name="key"/>: −1 to 1.</summary>
    public static double Fit(ReadOnlySpan<double> weights, MusicalKey key)
    {
        var profile = key.Minor ? MinorProfile : MajorProfile;
        double meanW = 0, meanP = 0;
        for (var i = 0; i < 12; i++) { meanW += weights[i]; meanP += profile[i]; }
        meanW /= 12;
        meanP /= 12;
        double cross = 0, ww = 0, pp = 0;
        for (var i = 0; i < 12; i++)
        {
            var w = weights[(i + key.Tonic) % 12] - meanW;
            var p = profile[i] - meanP;
            cross += w * p;
            ww += w * w;
            pp += p * p;
        }
        return ww <= 0 ? 0 : cross / Math.Sqrt(ww * pp);
    }

    /// <summary>The best fitting key and its fit; null when nothing sounds.</summary>
    public static (MusicalKey Key, double Fit)? Best(ReadOnlySpan<double> weights)
    {
        (MusicalKey, double)? best = null;
        for (var tonic = 0; tonic < 12; tonic++)
        {
            foreach (var minor in (ReadOnlySpan<bool>)[false, true])
            {
                var key = new MusicalKey(tonic, minor);
                var fit = Fit(weights, key);
                if (best is null || fit > best.Value.Item2) best = (key, fit);
            }
        }

        return best is { Item2: > 0 } ? best : null;
    }
}
