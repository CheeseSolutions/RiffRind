using System.Numerics;
using RiffRind.Dsp.Spectral;

namespace RiffRind.Dsp.Tests;

public sealed class FftTests
{
    private static (double[] Re, double[] Im) Signal(int n)
    {
        var rng = new Random(7);
        double[] re = new double[n], im = new double[n];
        for (var i = 0; i < n; i++) { re[i] = rng.NextDouble() - 0.5; im[i] = rng.NextDouble() - 0.5; }
        return (re, im);
    }

    /// <summary>The DFT by its definition, e^−iωt.</summary>
    private static (double[] Re, double[] Im) Dft(double[] re, double[] im)
    {
        var n = re.Length;
        double[] outRe = new double[n], outIm = new double[n];
        for (var k = 0; k < n; k++)
        {
            for (var t = 0; t < n; t++)
            {
                var a = -2 * Math.PI * k * t / n;
                outRe[k] += re[t] * Math.Cos(a) - im[t] * Math.Sin(a);
                outIm[k] += re[t] * Math.Sin(a) + im[t] * Math.Cos(a);
            }
        }

        return (outRe, outIm);
    }

    private static void Check<T>(int n, double tolerance) where T : struct, IFloatingPointIeee754<T>
    {
        var (re, im) = Signal(n);
        var (wantRe, wantIm) = Dft(re, im);
        var fft = new Fft<T>(n);
        var r = re.Select(T.CreateTruncating).ToArray();
        var i = im.Select(T.CreateTruncating).ToArray();

        fft.Forward(r, i);
        for (var k = 0; k < n; k++)
        {
            Assert.Equal(wantRe[k], double.CreateTruncating(r[k]), tolerance);
            Assert.Equal(wantIm[k], double.CreateTruncating(i[k]), tolerance);
        }

        fft.Inverse(r, i);
        for (var t = 0; t < n; t++)
        {
            Assert.Equal(re[t], double.CreateTruncating(r[t]), tolerance);
            Assert.Equal(im[t], double.CreateTruncating(i[t]), tolerance);
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(64)]
    [InlineData(1024)]
    public void Float_matches_the_dft_and_round_trips(int n) => Check<float>(n, 1e-3);

    [Theory]
    [InlineData(4)]
    [InlineData(64)]
    [InlineData(1024)]
    public void Double_matches_the_dft_and_round_trips(int n) => Check<double>(n, 1e-9);

    [Fact]
    public void Unscaled_inverse_leaves_the_factor_n()
    {
        var fft = new Fft<float>(8);
        float[] re = [1, 0, 0, 0, 0, 0, 0, 0], im = new float[8];
        fft.Forward(re, im);
        fft.Inverse(re, im, scale: false);
        Assert.Equal(8f, re[0], 1e-5f);
    }

    [Fact]
    public void Rejects_wrong_sizes()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Fft<double>(6));
        var fft = new Fft<double>(8);
        Assert.Throws<ArgumentException>(() => fft.Forward(new double[4], new double[8]));
    }
}
