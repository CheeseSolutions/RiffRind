namespace RiffRind.Songs.Sync;

/// <summary>A place in the chart (seconds, as the chart's file times it) and where the music has it (seconds into the audio).</summary>
public readonly record struct SyncPoint(double Chart, double Audio);

/// <summary>
/// Chart time → audio time for a chart whose music was added by the user: straight lines through the sync points.
/// No points: the times are the same. One point: a shift. More: the chart follows the recording's tempo from point
/// to point, and keeps the nearest stretch's tempo before the first and after the last. Immutable.
/// </summary>
public sealed class SyncMap
{
    /// <summary>The fastest and slowest a stretch may run against the chart: points closer than this are refused.</summary>
    public const double MinSlope = 0.25, MaxSlope = 4;

    private readonly SyncPoint[] _points;

    public static SyncMap Identity { get; } = new([]);

    /// <param name="points">Any order; points that would run the music backwards or absurdly fast are dropped.</param>
    public SyncMap(IEnumerable<SyncPoint> points)
    {
        var kept = new List<SyncPoint>();
        foreach (var p in points.Where(p => double.IsFinite(p.Chart) && double.IsFinite(p.Audio)).OrderBy(p => p.Chart))
            if (kept.Count == 0 || Fits(kept[^1], p)) kept.Add(p);
        _points = [.. kept];
    }

    private static bool Fits(SyncPoint a, SyncPoint b)
    {
        var chart = b.Chart - a.Chart;
        if (chart < 1e-3) return false;
        var slope = (b.Audio - a.Audio) / chart;
        return slope is >= MinSlope and <= MaxSlope;
    }

    public IReadOnlyList<SyncPoint> Points => _points;
    public bool IsIdentity => _points.Length == 0;

    /// <summary>The audio time of chart time <paramref name="chart"/>.</summary>
    public double Map(double chart)
    {
        if (_points.Length == 0) return chart;
        if (_points.Length == 1) return chart - _points[0].Chart + _points[0].Audio;
        var i = Segment(chart, byAudio: false);
        var (a, b) = (_points[i], _points[i + 1]);
        return a.Audio + (chart - a.Chart) * (b.Audio - a.Audio) / (b.Chart - a.Chart);
    }

    /// <summary>The chart time heard at audio time <paramref name="audio"/>.</summary>
    public double Inverse(double audio)
    {
        if (_points.Length == 0) return audio;
        if (_points.Length == 1) return audio - _points[0].Audio + _points[0].Chart;
        var i = Segment(audio, byAudio: true);
        var (a, b) = (_points[i], _points[i + 1]);
        return a.Chart + (audio - a.Audio) * (b.Chart - a.Chart) / (b.Audio - a.Audio);
    }

    /// <summary>Audio seconds per chart second at <paramref name="chart"/> (above 1: the recording is slower than the chart).</summary>
    public double SlopeAt(double chart)
    {
        if (_points.Length < 2) return 1;
        var i = Segment(chart, byAudio: false);
        return (_points[i + 1].Audio - _points[i].Audio) / (_points[i + 1].Chart - _points[i].Chart);
    }

    /// <summary>The stretch a time falls into: the index of its first point (the outer stretches reach to infinity).</summary>
    private int Segment(double time, bool byAudio)
    {
        var i = 0;
        while (i + 2 < _points.Length && (byAudio ? _points[i + 1].Audio : _points[i + 1].Chart) <= time) i++;
        return i;
    }

    /// <summary>The index of the point at chart time <paramref name="chart"/> (within <paramref name="tolerance"/> seconds), or -1.</summary>
    public int PointAt(double chart, double tolerance = 1e-3)
    {
        var best = -1;
        for (var i = 0; i < _points.Length; i++)
        {
            if (Math.Abs(_points[i].Chart - chart) <= tolerance && (best < 0 || Math.Abs(_points[i].Chart - chart) < Math.Abs(_points[best].Chart - chart)))
                best = i;
        }

        return best;
    }

    /// <summary>
    /// This map with chart time <paramref name="chart"/> heard at <paramref name="audio"/>: the point there is moved,
    /// or a new one is added. The audio time is kept between the neighbours' so that the music still runs forwards.
    /// </summary>
    public SyncMap With(double chart, double audio)
    {
        var points = _points.ToList();
        var at = PointAt(chart);
        if (at >= 0) points.RemoveAt(at);
        var next = points.FindIndex(p => p.Chart > chart);
        if (next < 0) next = points.Count;
        if (next > 0)
        {
            var before = points[next - 1];
            audio = Math.Clamp(audio, before.Audio + (chart - before.Chart) * MinSlope, before.Audio + (chart - before.Chart) * MaxSlope);
        }
        if (next < points.Count)
        {
            var after = points[next];
            audio = Math.Clamp(audio, after.Audio - (after.Chart - chart) * MaxSlope, after.Audio - (after.Chart - chart) * MinSlope);
        }
        points.Insert(next, new SyncPoint(chart, audio));
        return new SyncMap(points);
    }

    /// <summary>This map without the point at <paramref name="index"/>.</summary>
    public SyncMap Without(int index) => new(_points.Where((_, i) => i != index));
}
