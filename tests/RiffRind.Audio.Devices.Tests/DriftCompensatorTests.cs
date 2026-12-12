using Xunit.Abstractions;

namespace RiffRind.Audio.Devices.Tests;

public class DriftCompensatorTests(ITestOutputHelper output)
{
    /// <summary>
    /// Simulates an input device at 48 kHz × (1 + ppm) delivering <paramref name="inBlock"/>-frame blocks
    /// (with timing jitter) and a master callback pulling <paramref name="outBlock"/> frames at exactly 48 kHz.
    /// The input is a sine at <paramref name="freq"/>, so the output can be checked against the ideal one.
    /// </summary>
    private (DriftCompensator C, double ErrorDb, double MaxFillDeviation) Simulate(double ppm, int inBlock, int outBlock,
        double seconds, double freq = 1000, int targetFill = 256, double jitterMs = 0.3)
    {
        var c = new DriftCompensator(48000, 48000, targetFill);
        var inRate = 48000 * (1 + ppm * 1e-6);
        var rng = new Random(5);
        var inPushed = 0L;
        var inBuf = new float[inBlock];
        var outBuf = new float[outBlock];
        long blocks = 0;
        var nextInTime = 0.0;
        double errSq = 0, sigSq = 0, maxDev = 0;
        long outFrames = 0;
        var settle = 25.0;           // seconds before measuring quality and fill
        // Quality is judged per 2048-sample segment: fit a sine at the input frequency with free phase and
        // amplitude (slow timing wander of a few samples is inaudible and must not count), the residual is
        // distortion + noise.
        var segment = new List<float>(2048);

        for (var t = 0.0; t < seconds; t += (double)outBlock / 48000)
        {
            // Input blocks that are due by now (arrive with jitter).
            // Block k is complete at (k+1)·inBlock/inRate on the device clock and is delivered up to
            // jitterMs late (scheduling); the jitter does not accumulate.
            while (nextInTime <= t)
            {
                for (var i = 0; i < inBlock; i++) inBuf[i] = (float)(0.5 * Math.Sin(2 * Math.PI * freq * (inPushed + i) / inRate));
                c.Push(inBuf, (long)(nextInTime * 1e9));
                inPushed += inBlock;
                blocks++;
                nextInTime = blocks * inBlock / inRate + rng.NextDouble() * jitterMs / 1000;
            }
            c.Pull(outBuf, (long)(t * 1e9));
            if (t > settle)
            {
                maxDev = Math.Max(maxDev, Math.Abs(c.SmoothedFill - targetFill));
                foreach (var v in outBuf)
                {
                    segment.Add(v);
                    if (segment.Count < 2048) continue;
                    double ss = 0, sc = 0, s2 = 0, c2 = 0, sxc = 0;
                    for (var i = 0; i < segment.Count; i++)
                    {
                        var a = 2 * Math.PI * freq * i / 48000;
                        double sn = Math.Sin(a), cs = Math.Cos(a);
                        ss += segment[i] * sn; sc += segment[i] * cs; s2 += sn * sn; c2 += cs * cs; sxc += sn * cs;
                    }
                    // 2×2 least squares for x ≈ A sin + B cos.
                    var det = s2 * c2 - sxc * sxc;
                    var A = (ss * c2 - sc * sxc) / det;
                    var B = (sc * s2 - ss * sxc) / det;
                    for (var i = 0; i < segment.Count; i++)
                    {
                        var a = 2 * Math.PI * freq * i / 48000;
                        var fit = A * Math.Sin(a) + B * Math.Cos(a);
                        errSq += (segment[i] - fit) * (segment[i] - fit);
                        sigSq += fit * fit;
                    }
                    segment.Clear();
                }
            }
            outFrames += outBlock;
        }
        return (c, 10 * Math.Log10(errSq / sigSq), maxDev);
    }

    [Theory]
    [InlineData(0, 64, 64)]
    [InlineData(150, 64, 64)]
    [InlineData(-300, 64, 64)]
    [InlineData(250, 480, 64)]      // WASAPI-style 10 ms input packets into a 64-frame master
    [InlineData(-120, 32, 128)]
    [InlineData(900, 64, 64)]       // near the ±1000 ppm range limit
    [InlineData(-900, 128, 64)]
    public void Locks_to_the_drift_without_glitches(double ppm, int inBlock, int outBlock)
    {
        var target = DriftCompensator.RecommendedTargetFill(inBlock, outBlock, 48000, jitterMs: 0.3 + 0.2);
        var (c, errorDb, maxDev) = Simulate(ppm, inBlock, outBlock, seconds: 90, targetFill: target);
        output.WriteLine($"ppm {ppm}: drift {c.DriftPpm:F1} ppm (ratio {c.CorrectionPpm:F1}), fill {c.SmoothedFill:F1}/{target} (max dev {maxDev:F1}), error {errorDb:F1} dB, underruns {c.Underruns}, resyncs {c.Resyncs}, overruns {c.Overruns}");
        Assert.Equal(0, c.Underruns);
        Assert.Equal(0, c.Resyncs);
        Assert.Equal(0, c.Overruns);
        Assert.InRange(c.DriftPpm, ppm - 5, ppm + 5);          // measured drift
        Assert.InRange(maxDev, 0, 8);                           // fill stays at the target once settled
        Assert.InRange(c.TargetFill, 0, inBlock + outBlock + 40); // and that target is tight
        Assert.True(errorDb < -60, $"output error {errorDb:F1} dB vs an ideal sine");
        c.Dispose();
    }

    [Fact]
    public void Resampling_quality_across_the_guitar_range()
    {
        foreach (var f in new[] { 82.4, 440.0, 2000.0, 8000.0 })
        {
            var (c, errorDb, _) = Simulate(200, 64, 64, seconds: 40, freq: f, jitterMs: 0);
            output.WriteLine($"{f} Hz: error {errorDb:F1} dB");
            Assert.True(errorDb < -70, $"{f} Hz: {errorDb:F1} dB");
            c.Dispose();
        }
    }

    [Fact]
    public void Drops_a_backlog_burst_instead_of_slewing_for_minutes()
    {
        const int target = 162;
        using var c = new DriftCompensator(48000, 48000, target);
        var block = new float[64];
        var outBuf = new float[64];
        long t = 0;
        const long period = 1_333_333;
        for (var i = 0; i < 1000; i++, t += period) { c.Push(block, t); c.Pull(outBuf, t); }
        c.Push(new float[3 * target], t);                   // a backlog arrives at once
        for (var i = 0; i < 750; i++, t += period) { c.Push(block, t); c.Pull(outBuf, t); }  // 1 s
        Assert.InRange(c.SmoothedFill, target - 8, target + 8);
        Assert.Equal(1, c.Resyncs);                          // one discontinuity, reported
        Assert.InRange(c.DriftPpm, -50, 50);                 // and the drift estimate wasn't wound up
        Assert.Equal(0, c.Underruns);
    }

    [Fact]
    public void A_large_fill_error_does_not_wind_up_the_drift_estimate()
    {
        // Input arrives in late bursts at first (as Wine does), then steadily; no real drift.
        const int target = 600;
        using var c = new DriftCompensator(48000, 48000, target);
        var block = new float[480];
        var outBuf = new float[480];
        long t = 0;
        const long period = 10_000_000;
        for (var i = 0; i < 3; i++) c.Push(block, t);       // prime
        for (var i = 0; i < 20; i++, t += period)            // 200 ms of a starving input: 1 block per 2 periods
        {
            if (i % 2 == 0) c.Push(block, t);
            c.Pull(outBuf, t);
        }
        var maxDrift = 0.0;
        for (var i = 0; i < 1000; i++, t += period)          // then steady for 10 s
        {
            c.Push(block, t);
            c.Pull(outBuf, t);
            if (i > 300) maxDrift = Math.Max(maxDrift, Math.Abs(c.DriftPpm));
        }
        Assert.InRange(maxDrift, 0, 20);                     // locked within 3 s, not pinned at ±1000 ppm
        Assert.InRange(c.SmoothedFill, target - 10, target + 10);
    }

    [Fact]
    public void Recovers_from_an_input_stall()
    {
        using var c = new DriftCompensator(48000, 48000, 256);
        var block = new float[64];
        var outBuf = new float[64];
        for (var i = 0; i < 2000; i++) { c.Push(block); c.Pull(outBuf); }
        for (var i = 0; i < 20; i++) c.Pull(outBuf);   // input stalls for 20 blocks
        Assert.True(c.Underruns >= 1);
        var before = c.Underruns;
        for (var i = 0; i < 8; i++) c.Push(block);      // refill
        for (var i = 0; i < 4000; i++) { c.Push(block); c.Pull(outBuf); }
        Assert.Equal(before, c.Underruns);
    }

    [Fact]
    public void Push_and_pull_do_not_allocate()
    {
        using var c = new DriftCompensator(48000, 48000, 256);
        var block = new float[64];
        var outBuf = new float[64];
        for (var i = 0; i < 100; i++) { c.Push(block); c.Pull(outBuf); }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) { c.Push(block); c.Pull(outBuf); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
