using Fretbuzz.Audio.Engine.Core;

namespace Fretbuzz.Audio.Engine.Tests;

public class TimingHistogramTests
{
    [Fact]
    public void PercentilesUseBucketUpperEdges()
    {
        var h = new TimingHistogram(bucketMicros: 10, bucketCount: 100);
        for (var i = 0; i < 99; i++) h.Record(5);
        h.Record(500);
        Assert.Equal(10, h.Percentile(0.5));
        Assert.Equal(10, h.Percentile(0.99));
        Assert.Equal(510, h.Percentile(1.0));
        Assert.Equal(500, h.MaxMicros);
        Assert.Equal(1, h.CountAtOrAbove(100));
    }

    [Fact]
    public void OverflowGoesToLastBucket()
    {
        var h = new TimingHistogram(bucketMicros: 10, bucketCount: 10);
        h.Record(1_000_000);
        Assert.Equal(1, h.CountAtOrAbove(90));
        Assert.Equal(1_000_000, h.MaxMicros);
    }

    [Fact]
    public void RecordDoesNotAllocate()
    {
        var h = new TimingHistogram();
        h.Record(1);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10_000; i++) h.Record(i);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
