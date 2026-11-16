using System.Runtime.Intrinsics;
using System.Runtime.InteropServices;
using Fretbuzz.Dsp.Nam;
using Xunit.Abstractions;

namespace Fretbuzz.Dsp.Tests;

/// <summary>The C# WaveNet against NeuralAmpModelerCore's reference output (S3).</summary>
public unsafe class NamTests(ITestOutputHelper output)
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "nam", name);
    private static float[] Raw(string name) => MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Fixture(name))).ToArray();

    private static float[] Render(WaveNet net, float[] input, int block)
    {
        var y = new float[input.Length];
        fixed (float* x = input, o = y)
            for (var i = 0; i < input.Length; i += block) net.Process(x + i, o + i, Math.Min(block, input.Length - i));
        return y;
    }

    [Theory]
    [InlineData("wavenet_a1_standard", 64)]
    [InlineData("wavenet_a1_standard", 1)]
    [InlineData("wavenet_a1_standard", 200)]
    [InlineData("wavenet", 64)]
    public void Matches_the_reference_implementation(string model, int block)
    {
        using var net = new WaveNet(NamModel.Load(Fixture(model + ".nam")));
        var input = Raw("input.f32");
        var expected = Raw(model + ".ref.f32");
        var actual = Render(net, input, block);
        double maxErr = 0, sumSq = 0, refSq = 0;
        var worst = 0;
        for (var i = 0; i < input.Length; i++)
        {
            var e = Math.Abs(actual[i] - expected[i]);
            if (e > maxErr) { maxErr = e; worst = i; }
            sumSq += e * e;
            refSq += expected[i] * expected[i];
        }
        var errDb = 10 * Math.Log10(sumSq / refSq);
        output.WriteLine($"{model} @ {block}: max |err| {maxErr:E2} at {worst} (ref {expected[worst]:F5}), error energy {errDb:F1} dB re signal, receptive field {net.ReceptiveField}");
        Assert.True(maxErr < 1e-4, $"max error {maxErr:E2}");
        Assert.True(errDb < -90, $"error {errDb:F1} dB");
    }

    [Fact]
    public void Tanh_is_accurate()
    {
        double max = 0;
        for (var x = -12f; x <= 12f; x += 0.0007f)
        {
            var y = WaveNet.Tanh(System.Runtime.Intrinsics.Vector256.Create(x)).ToScalar();
            max = Math.Max(max, Math.Abs(y - Math.Tanh(x)));
        }
        output.WriteLine($"tanh max abs error {max:E2}");
        Assert.True(max < 1e-6);
    }

    [Fact]
    public void Processing_does_not_allocate_and_reset_restores_the_start()
    {
        using var net = new WaveNet(NamModel.Load(Fixture("wavenet_a1_standard.nam")));
        var input = Raw("input.f32");
        var first = Render(net, input[..4800], 64);
        net.Reset();
        var x = input[..4800];
        var y = new float[4800];
        var before = GC.GetAllocatedBytesForCurrentThread();
        fixed (float* px = x, py = y)
            for (var i = 0; i < 4800; i += 64) net.Process(px + i, py + i, 64);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(first, y);
    }

    [Fact]
    public void Rejects_unsupported_architectures_with_a_clear_message()
    {
        var e = Assert.Throws<NotSupportedException>(() => NamModel.Parse("""{"version":"0.5.4","architecture":"LSTM","config":{},"weights":[]}"""u8));
        Assert.Contains("LSTM", e.Message);
        var bad = File.ReadAllText(Fixture("wavenet.nam")).Replace("\"weights\": [", "\"weights\": [0.5, ");
        Assert.Throws<InvalidDataException>(() => new WaveNet(NamModel.Parse(System.Text.Encoding.UTF8.GetBytes(bad))));
    }
}
