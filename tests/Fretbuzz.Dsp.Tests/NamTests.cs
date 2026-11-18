using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Fretbuzz.Dsp.Nam;
using Fretbuzz.Formats.Nam;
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
    [InlineData("A2", 64)]   // SlimmableContainer of A2 WaveNets (TONE3000's current format)
    [InlineData("A2", 1)]
    [InlineData("A2", 200)]
    public void Matches_the_reference_implementation(string model, int block) =>
        Compare(model, Fixture(model + ".nam"), Raw(model + ".ref.f32"), block);

    /// <summary>
    /// Your own captures: set FRETBUZZ_NAM_REF_DIR to a folder of <c>x.nam</c> + <c>x.ref.f32</c> (NAM's
    /// <c>tools/render</c> output for Fixtures/nam/input.f32, raw float32). Captures aren't committed: their own licenses.
    /// </summary>
    [Fact]
    public void Matches_the_reference_for_local_captures()
    {
        var dir = Environment.GetEnvironmentVariable("FRETBUZZ_NAM_REF_DIR");
        if (string.IsNullOrEmpty(dir)) { output.WriteLine("FRETBUZZ_NAM_REF_DIR not set: nothing to compare"); return; }
        var files = Directory.GetFiles(dir, "*.nam");
        Assert.NotEmpty(files);
        foreach (var file in files)
            Compare(Path.GetFileNameWithoutExtension(file), file,
                MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(Path.ChangeExtension(file, ".ref.f32"))).ToArray(), 64);
    }

    private void Compare(string model, string path, float[] expected, int block)
    {
        using var net = new WaveNet(NamFile.Load(path));
        var input = Raw("input.f32");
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
        using var net = new WaveNet(NamFile.Load(Fixture("wavenet_a1_standard.nam")));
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
        var e = Assert.Throws<NotSupportedException>(() => NamFile.Parse("""{"version":"0.5.4","architecture":"LSTM","config":{},"weights":[]}"""u8));
        Assert.Contains("LSTM", e.Message);
        var bad = File.ReadAllText(Fixture("wavenet.nam")).Replace("\"weights\": [", "\"weights\": [0.5, ");
        Assert.Throws<InvalidDataException>(() => new WaveNet(NamFile.Parse(System.Text.Encoding.UTF8.GetBytes(bad))));
    }
}
