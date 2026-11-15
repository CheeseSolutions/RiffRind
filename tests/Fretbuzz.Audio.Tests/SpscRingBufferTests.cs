using Fretbuzz.Audio;

namespace Fretbuzz.Audio.Tests;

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
