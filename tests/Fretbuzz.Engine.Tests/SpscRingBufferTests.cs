using Fretbuzz.Engine.Core;

namespace Fretbuzz.Engine.Tests;

public class SpscRingBufferTests
{
    [Fact]
    public void CapacityIsRoundedUpToPowerOfTwo() =>
        Assert.Equal(128, new SpscRingBuffer<float>(100).Capacity);

    [Fact]
    public void WriteStopsWhenFull()
    {
        var ring = new SpscRingBuffer<int>(4);
        Assert.Equal(4, ring.Write([1, 2, 3, 4, 5, 6]));
        Assert.Equal(0, ring.Write([7]));
        Assert.Equal(0, ring.Free);
    }

    [Fact]
    public void ReadWrapsAroundTheEnd()
    {
        var ring = new SpscRingBuffer<int>(4);
        ring.Write([1, 2, 3]);
        Span<int> tmp = stackalloc int[2];
        Assert.Equal(2, ring.Read(tmp));
        ring.Write([4, 5, 6]); // wraps
        Span<int> all = stackalloc int[8];
        var n = ring.Read(all);
        Assert.Equal([3, 4, 5, 6], all[..n].ToArray());
    }

    [Fact]
    public void SkipDropsItems()
    {
        var ring = new SpscRingBuffer<int>(8);
        ring.Write([1, 2, 3, 4]);
        Assert.Equal(3, ring.Skip(3));
        Span<int> one = stackalloc int[4];
        Assert.Equal(1, ring.Read(one));
        Assert.Equal(4, one[0]);
    }

    [Fact]
    public void ConcurrentProducerAndConsumerKeepOrder()
    {
        const int total = 2_000_000;
        var ring = new SpscRingBuffer<int>(1024);
        var producer = new Thread(() =>
        {
            Span<int> chunk = stackalloc int[37];
            var next = 0;
            while (next < total)
            {
                var n = Math.Min(chunk.Length, total - next);
                for (var i = 0; i < n; i++) chunk[i] = next + i;
                var written = 0;
                while (written < n) written += ring.Write(chunk[written..n]);
                next += n;
            }
        });
        producer.Start();

        Span<int> buf = stackalloc int[53];
        var expected = 0;
        while (expected < total)
        {
            var n = ring.Read(buf);
            for (var i = 0; i < n; i++) Assert.Equal(expected++, buf[i]);
        }
        producer.Join();
        Assert.Equal(0, ring.Count);
    }
}

public class NativeFloatRingTests
{
    [Fact]
    public void Wraps_drops_when_full_and_skips()
    {
        var ring = NativeFloatRing.Allocate(8);
        try
        {
            Assert.Equal(8, ring.Capacity);
            Assert.Equal(6, ring.Write([1, 2, 3, 4, 5, 6]));
            var buf = new float[4];
            Assert.Equal(4, ring.Read(buf));
            Assert.Equal([1f, 2, 3, 4], buf);
            Assert.Equal(6, ring.Write([7, 8, 9, 10, 11, 12, 13, 14])); // wraps; 2 dropped
            Assert.Equal(2, ring.Dropped);
            ring.SkipTo(3);
            Assert.Equal(3, ring.Read(buf));
            Assert.Equal([10f, 11, 12], buf[..3]);
        }
        finally { ring.Free(); }
    }

    [Fact]
    public void Concurrent_producer_and_consumer_see_every_sample_in_order()
    {
        var ring = NativeFloatRing.Allocate(256);
        try
        {
            const int total = 200_000;
            var producer = new Thread(() =>
            {
                var chunk = new float[64];
                for (var next = 0; next < total;)
                {
                    var n = Math.Min(chunk.Length, total - next);
                    for (var i = 0; i < n; i++) chunk[i] = next + i;
                    var w = ring.Write(chunk.AsSpan(0, n));
                    next += w;
                    if (w == 0) Thread.Yield();
                }
            });
            // The producer retries what didn't fit, so "dropped" counts retries here; order is what matters.
            producer.Start();
            var buf = new float[100];
            var expected = 0;
            while (expected < total)
            {
                var n = ring.Read(buf);
                for (var i = 0; i < n; i++) Assert.Equal(expected++, buf[i]);
                if (n == 0) Thread.Yield();
            }
            producer.Join();
        }
        finally { ring.Free(); }
    }
}
