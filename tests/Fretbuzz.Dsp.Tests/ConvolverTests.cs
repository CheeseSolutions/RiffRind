using Fretbuzz.Dsp.Spectral;
using Xunit.Abstractions;

namespace Fretbuzz.Dsp.Tests;

public unsafe class ConvolverTests(ITestOutputHelper output)
{
    private static float[] Direct(float[] x, float[] h)
    {
        var y = new float[x.Length];
        for (var n = 0; n < x.Length; n++)
        {
            double s = 0;
            for (var k = 0; k < h.Length && k <= n; k++) s += (double)h[k] * x[n - k];
            y[n] = (float)s;
        }
        return y;
    }

    [Theory]
    [InlineData(64, 9600)]
    [InlineData(16, 1000)]
    [InlineData(32, 37)]
    public void Matches_direct_convolution_with_zero_latency(int block, int irLength)
    {
        var rng = new Random(2);
        var h = new float[irLength];
        for (var i = 0; i < irLength; i++) h[i] = (float)((rng.NextDouble() - 0.5) * Math.Exp(-i / (irLength / 5.0)));
        var x = new float[block * 300];
        for (var i = 0; i < x.Length; i++) x[i] = (float)(rng.NextDouble() - 0.5);
        var expected = Direct(x, h);
        using var conv = new Convolver(h, block);
        var y = new float[x.Length];
        fixed (float* px = x, py = y)
            for (var o = 0; o < x.Length; o += block) conv.Process(px + o, py + o);
        double err = 0, sig = 0;
        for (var i = 0; i < x.Length; i++) { err += Math.Pow(y[i] - expected[i], 2); sig += expected[i] * expected[i]; }
        var db = 10 * Math.Log10(err / sig);
        output.WriteLine($"B={block}, IR {irLength}: error {db:F1} dB, partitions {conv.Partitions}");
        Assert.True(db < -110, $"{db:F1} dB");
    }

    [Fact]
    public void Does_not_allocate()
    {
        using var conv = new Convolver(new float[4800], 64);
        var x = new float[64];
        fixed (float* p = x)
        {
            // Past the JIT's 30-call tier-up threshold first: the thread crossing it can allocate in the runtime.
            for (var i = 0; i < 100; i++) conv.Process(p, p);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) conv.Process(p, p);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
