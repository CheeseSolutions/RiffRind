using Fretbuzz.Dsp.Effects;
using Fretbuzz.Dsp.Nam;
using Fretbuzz.Dsp.Resampling;
using Fretbuzz.Formats.Nam;
using Fretbuzz.Formats.Wav;
using Xunit.Abstractions;

namespace Fretbuzz.Dsp.Tests;

public sealed unsafe class AmpCabTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fretbuzz-ampcab").FullName;
    private static string Model(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "nam", name + ".nam");

    private static void Run(Effect e, float[] x, int block, Action<int>? before = null)
    {
        var dry = new float[Math.Max(block, 64)];
        var dry2 = new float[Math.Max(block, 64)];
        fixed (float* p = x, d = dry, d2 = dry2)
            for (var o = 0; o < x.Length; o += block)
            {
                before?.Invoke(o);
                e.Run(p + o, null, Math.Min(block, x.Length - o), d, d2);
            }
    }

    private static float[] Plucks(int n)
    {
        var x = new float[n];
        var rng = new Random(4);
        for (var i = 0; i < n; i++) x[i] = (float)(0.3 * Math.Sin(i * 0.03) * Math.Exp(-(i % 12000) / 6000.0) + (rng.NextDouble() - 0.5) * 0.01);
        return x;
    }

    [Fact]
    public void Amp_output_equals_the_model()
    {
        using var amp = new Amp();
        amp.SetParam(Amp.Type.IndexOf("normalize"), 0);
        amp.SnapParams();
        amp.SetSampleRate(48000);
        amp.SetResource(Amp.Prepare(NamFile.Load(Model("wavenet_a1_standard"))), Model("wavenet_a1_standard"), live: false);
        using var reference = new WaveNet(NamFile.Load(Model("wavenet_a1_standard")));
        var x = Plucks(9600);
        var expected = (float[])x.Clone();
        fixed (float* p = expected) reference.Process(p, p, expected.Length);
        Run(amp, x, 64);
        var err = x.Zip(expected, (a, b) => Math.Abs(a - b)).Max();
        output.WriteLine($"max |amp − model| = {err:E2}");
        Assert.True(err < 1e-6);
        Assert.False(amp.RateMismatch);
    }

    [Fact]
    public void Swapping_the_model_live_dips_without_clicks_or_allocation()
    {
        using var amp = new Amp();
        amp.SnapParams();
        amp.SetSampleRate(48000);
        amp.SetResource(Amp.Prepare(NamFile.Load(Model("wavenet_a1_standard"))), Model("wavenet_a1_standard"), live: false);
        var x = Plucks(48000);
        long allocated = 0;
        Run(amp, x, 64, o =>
        {
            if (o == 9600) amp.SetResource(Amp.Prepare(NamFile.Load(Model("wavenet"))), Model("wavenet"), live: true);
            if (o == 9664) allocated = GC.GetAllocatedBytesForCurrentThread();
            if (o == 64 * 468) Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocated); // 29952: on the block grid
        });
        Assert.All(x, v => Assert.True(float.IsFinite(v)));
        // Around the swap the output dips to silence and back: no step larger than the playing itself makes.
        var steady = Measure.MaxStep(x.AsSpan(2000, 7000));
        var swap = Measure.MaxStep(x.AsSpan(9600, 2400));
        var minAround = x.Skip(9600).Take(1200).Min(Math.Abs);
        output.WriteLine($"steady max step {steady:F4}, around swap {swap:F4}, min |y| {minAround:E1}");
        Assert.True(swap <= steady * 1.5 + 0.005);
        Assert.Equal("wavenet.nam", Path.GetFileName(amp.ResourceKey));
        amp.SetResource(null, null, live: true); // unload: collects the retired model too
    }

    private string WriteWav(float[] samples, int rate, int bits, int channels = 1, bool extensible = false)
    {
        var path = Path.Combine(_dir, $"ir{bits}{channels}{extensible}.wav");
        using var w = new BinaryWriter(File.Create(path));
        var bytes = bits / 8;
        var format = bits == 64 ? 3 : 1;
        var data = samples.Length * bytes * channels;
        var fmtSize = extensible ? 40 : 16;
        w.Write("RIFF"u8); w.Write(4 + 8 + fmtSize + 8 + data); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(fmtSize); w.Write((ushort)(extensible ? 0xFFFE : format)); w.Write((ushort)channels);
        w.Write(rate); w.Write(rate * bytes * channels); w.Write((ushort)(bytes * channels)); w.Write((ushort)bits);
        if (extensible) { w.Write((ushort)22); w.Write((ushort)bits); w.Write(0); w.Write((ushort)format); w.Write(new byte[14]); }
        w.Write("data"u8); w.Write(data);
        foreach (var s in samples)
            for (var c = 0; c < channels; c++)
                switch (bits)
                {
                    case 16: w.Write((short)Math.Round(s * 32767)); break;
                    case 24: var v = (int)Math.Round(s * 8388607); w.Write((byte)v); w.Write((byte)(v >> 8)); w.Write((byte)(v >> 16)); break;
                    case 32: w.Write((int)Math.Round(s * 2147483647.0)); break;
                    default: w.Write((double)s); break;
                }
        return path;
    }

    [Theory]
    [InlineData(16, 1, false)]
    [InlineData(24, 2, false)]
    [InlineData(32, 1, true)]
    [InlineData(64, 1, false)]
    public void Wav_reader_reads_pcm_and_float(int bits, int channels, bool extensible)
    {
        var samples = new[] { 0.5f, -0.25f, 0.125f, 0f, -1f };
        var (read, rate) = WavFile.ReadMono(WriteWav(samples, 44100, bits, channels, extensible));
        Assert.Equal(44100, rate);
        Assert.Equal(samples.Length, read.Length);
        for (var i = 0; i < samples.Length; i++) Assert.Equal(samples[i], read[i], bits == 16 ? 4 : 6);
    }

    [Fact]
    public void Resampling_keeps_frequencies()
    {
        var x = Measure.Sine(1000, 44100, 44100, 0.5);
        var y = SincResampler.Resample(x, 44100, 48000);
        Assert.Equal(48000, y.Length);
        var amplitude = Measure.Amplitude(y.AsSpan(4800, 38400), 1000, 48000);
        output.WriteLine($"1 kHz after 44.1→48 kHz: {amplitude:F4}");
        Assert.InRange(amplitude, 0.495, 0.505);
    }

    [Theory]
    [InlineData(64, 0)]
    [InlineData(48, 0)]   // 16-frame partitions
    [InlineData(40, 0)]   // 8-frame partitions
    [InlineData(37, 8)]   // odd blocks: FIFO, 8 frames late
    public void Cab_convolves_with_zero_latency_for_blocks_of_multiples_of_8(int block, int latency)
    {
        var ir = new float[700];
        var rng = new Random(9);
        for (var i = 0; i < ir.Length; i++) ir[i] = (float)((rng.NextDouble() - 0.5) * Math.Exp(-i / 100.0));
        using var cab = new Cab();
        cab.SnapParams();
        cab.SetSampleRate(48000);
        cab.SetResource(Cab.Prepare(ir, 48000, 48000), "ir", live: false);
        var energy = Math.Sqrt(ir.Sum(v => (double)v * v));
        var x = Plucks(block * 100);
        var expected = new float[x.Length];
        for (var n = 0; n < x.Length; n++)
        {
            double s = 0;
            for (var k = 0; k < ir.Length && k <= n - latency; k++) s += ir[k] / energy * x[n - latency - k];
            expected[n] = (float)s;
        }
        Run(cab, x, block);
        var err = x.Zip(expected, (a, b) => Math.Abs(a - b)).Max();
        output.WriteLine($"block {block}: max error {err:E2}");
        Assert.True(err < 1e-5);
    }

    [Fact]
    public void Blocks_reject_resources_prepared_for_another_effect()
    {
        using var amp = new Amp();
        using var cab = new Cab();
        using var gate = new Gate();
        using var ir = Cab.Prepare([1f, 0.5f], 48000, 48000);
        Assert.Throws<ArgumentException>(() => amp.SetResource(ir, "ir", live: false));
        Assert.Throws<ArgumentException>(() => gate.SetResource(ir, "ir", live: false));
        cab.SetResource(ir, "ir", live: false);
        Assert.Equal("ir", cab.ResourceKey);
        cab.SetResource(null, null, live: false); // disposes ir; disposing it again (using) is harmless
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}
