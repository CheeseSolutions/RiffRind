using System.Diagnostics;
using System.Runtime.Intrinsics;
using RiffRind.Dsp.Nam;
using RiffRind.Formats.Nam;

// rrbench nam <model.nam> [block=64] [seconds=2] [repeats=15]: CPU cost of a NAM model as % of one core in real time.
// rrbench conv <ir ms> [block=64]: CPU cost of the partitioned convolver.
// rrbench effects [block=128] [ir.wav] [model.nam]: every built-in effect (see Effects.cs).
if (args.Length >= 1 && args[0] == "effects") return EffectsBench.Run(args);
// rrbench render: a hash of every built-in effect's output at several settings (see Render.cs), to compare two builds.
if (args.Length >= 1 && args[0] == "render") return RenderCheck.Run();
// rrbench layers [block=128]: one WaveNet layer array written four ways (see Layers.cs).
if (args.Length >= 1 && args[0] == "layers") return LayersBench.Run(args);
if (args.Length >= 2 && args[0] == "conv") return BenchConv(double.Parse(args[1]), args.Length > 2 ? int.Parse(args[2]) : 64);
if (args.Length < 2 || args[0] != "nam") { Console.Error.WriteLine("usage: rrbench nam <model.nam> [block] [seconds] [repeats] | conv <ir ms> [block]"); return 1; }
var block = args.Length > 2 ? int.Parse(args[2]) : 64;
var seconds = args.Length > 3 ? double.Parse(args[3]) : 2;
var repeats = args.Length > 4 ? int.Parse(args[4]) : 15;
Console.WriteLine($"Vector256 accelerated: {Vector256.IsHardwareAccelerated}, AOT: {!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");

var model = NamFile.Load(args[1]);
using var net = new WaveNet(model);
var frames = (int)(model.SampleRate * seconds);
var input = new float[frames];
var output = new float[block];
var rng = new Random(1);
for (var i = 0; i < frames; i++) input[i] = (float)(Math.Sin(i * 0.05) * 0.3 + (rng.NextDouble() - 0.5) * 0.05);

var times = new List<double>();
var worstBlockUs = 0.0;
for (var r = 0; r < repeats + 3; r++)
{
    var sw = Stopwatch.StartNew();
    for (var i = 0; i + block <= frames; i += block)
    {
        var t0 = Stopwatch.GetTimestamp();
        net.Process(input.AsSpan(i, block), output);
        if (r >= 3) worstBlockUs = Math.Max(worstBlockUs, Stopwatch.GetElapsedTime(t0).TotalMicroseconds);
    }
    if (r >= 3) times.Add(sw.Elapsed.TotalSeconds); // first 3: warm-up (and tiering under JIT)
}
times.Sort();
var median = times[times.Count / 2];
var blockUs = median / (frames / block) * 1e6;
Console.WriteLine($"{Path.GetFileName(args[1])} @ {block} frames: {median / seconds * 100:F2} % of one core (median of {repeats}), " +
    $"{blockUs:F1} µs per block of {block * 1e6 / model.SampleRate:F0} µs, worst block {worstBlockUs:F0} µs");
return 0;

static int BenchConv(double irMs, int block)
{
    var ir = new float[(int)(48 * irMs)];
    var rng = new Random(1);
    for (var i = 0; i < ir.Length; i++) ir[i] = (float)((rng.NextDouble() - 0.5) * Math.Exp(-i / 2000.0));
    using var conv = new RiffRind.Dsp.Spectral.Convolver(ir, block);
    var x = new float[block];
    var blocks = 48000 * 2 / block;
    var times = new List<double>();
    for (var r = 0; r < 18; r++)
    {
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < blocks; i++) conv.Process(x, x);
        if (r >= 3) times.Add(sw.Elapsed.TotalSeconds);
    }
    times.Sort();
    var median = times[times.Count / 2];
    Console.WriteLine($"convolver: IR {irMs} ms ({ir.Length} taps, {conv.Partitions} partitions) @ {block}: {median / 2 * 100:F2} % of one core, {median / blocks * 1e6:F1} µs per block");
    return 0;
}
