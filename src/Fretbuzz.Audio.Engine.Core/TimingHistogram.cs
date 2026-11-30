namespace Fretbuzz.Audio.Engine.Core;

/// <summary>
/// Fixed-bucket histogram of durations in microseconds. <see cref="Record"/> is allocation-free and
/// meant for a single writer (the audio thread). Readers on other threads see approximate values,
/// which is fine for statistics.
/// </summary>
public sealed class TimingHistogram
{
    private readonly long[] _buckets;
    private long _count;
    private long _sumMicros;
    private long _maxMicros;

    /// <param name="bucketMicros">Width of each bucket.</param>
    /// <param name="bucketCount">Values beyond the last bucket go into the last bucket.</param>
    public TimingHistogram(int bucketMicros = 10, int bucketCount = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bucketMicros, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(bucketCount, 2);
        BucketMicros = bucketMicros;
        _buckets = new long[bucketCount];
    }

    public int BucketMicros { get; }
    public int BucketCount => _buckets.Length;
    public long Count => Volatile.Read(ref _count);
    public long MaxMicros => Volatile.Read(ref _maxMicros);
    public double MeanMicros => Count == 0 ? 0 : (double)Volatile.Read(ref _sumMicros) / Count;

    public void Record(long micros)
    {
        if (micros < 0) micros = 0;
        var index = (int)Math.Min(micros / BucketMicros, _buckets.Length - 1);
        _buckets[index]++;
        _sumMicros += micros;
        if (micros > _maxMicros) _maxMicros = micros;
        Volatile.Write(ref _count, _count + 1);
    }

    /// <summary>Upper edge (in µs) of the bucket that holds the given quantile (0..1).</summary>
    public long Percentile(double quantile)
    {
        var total = Count;
        if (total == 0) return 0;
        var target = (long)Math.Ceiling(Math.Clamp(quantile, 0, 1) * total);
        long seen = 0;
        for (var i = 0; i < _buckets.Length; i++)
        {
            seen += Volatile.Read(ref _buckets[i]);
            if (seen >= target) return (long)(i + 1) * BucketMicros;
        }
        return MaxMicros;
    }

    /// <summary>Number of recorded values ≥ <paramref name="micros"/> (bucket resolution).</summary>
    public long CountAtOrAbove(long micros)
    {
        long n = 0;
        for (var i = (int)Math.Min(micros / BucketMicros, _buckets.Length - 1); i < _buckets.Length; i++)
            n += Volatile.Read(ref _buckets[i]);
        return n;
    }

    public void Reset()
    {
        Array.Clear(_buckets);
        _count = _sumMicros = _maxMicros = 0;
    }
}
