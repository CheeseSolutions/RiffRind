using System.Diagnostics;
using Fretbuzz.Dsp.Effects;
using Fretbuzz.Formats.Nam;

/// <summary>fbbench effects [block=128] [ir.wav] [model.nam]: µs per block for every built-in effect, alone and as a chain.</summary>
internal static class EffectsBench
{
    private const int Rate = 48000;

    public static int Run(string[] args)
    {
        var block = args.Length > 1 ? int.Parse(args[1]) : 128;
        var irPath = args.Length > 2 ? args[2] : null;
        var modelPath = args.Length > 3 ? args[3] : null;
        Console.WriteLine($"{"effect",-12} µs/block of {block} (median of 21, 2 s each)");
        foreach (var info in EffectCatalog.All)
        {
            var e = Make(info.Type, irPath, modelPath);
            if (e is null) continue;
            Report(info.Type, new Chain([e]), block);
        }
        string[] board = ["gate", "compressor", "wah", "overdrive", "eq", "chorus", "phaser", "delay", "reverb", "volume"];
        Report("board", new Chain([.. board.Select(t => Make(t, null, null)!)]), block);
        return 0;
    }

    private static Effect? Make(string type, string? irPath, string? modelPath)
    {
        var e = EffectCatalog.Create(type)!;
        if (type == "cab")
        {
            if (irPath is null) return null;
            var (samples, rate) = ReadMonoWav(irPath);
            e.SetResource(Cab.Prepare(samples, rate, Rate), irPath, live: false);
        }
        if (type == "amp")
        {
            if (modelPath is null) return null;
            e.SetResource(Amp.Prepare(NamFile.Load(modelPath)), modelPath, live: false);
        }
        e.SnapParams();
        return e;
    }

    private static void Report(string name, Chain chain, int block)
    {
        var frames = Rate * 2;
        var input = new float[frames];
        var rng = new Random(1);
        for (var i = 0; i < frames; i++) input[i] = (float)(Math.Sin(i * 0.05) * 0.3 + (rng.NextDouble() - 0.5) * 0.05);
        var l = new float[block];
        var r = new float[block];
        var sl = new float[block];
        var sr = new float[block];
        var times = new List<double>();
        for (var rep = 0; rep < 26; rep++)
        {
            var sw = Stopwatch.StartNew();
            for (var o = 0; o + block <= frames; o += block)
            {
                input.AsSpan(o, block).CopyTo(l);
                chain.Process(l, r, Rate, sl, sr);
            }
            if (rep >= 5) times.Add(sw.Elapsed.TotalSeconds); // warm-up and tiering
        }
        times.Sort();
        Console.WriteLine($"{name,-12} {times[times.Count / 2] / (frames / block) * 1e6,8:F2}");
        foreach (var b in chain.Blocks) b.Dispose();
    }

    private static (float[] Samples, double Rate) ReadMonoWav(string path)
    {
        // Minimal PCM16/24/float32 reader for the bench (first channel).
        var bytes = File.ReadAllBytes(path);
        int pos = 12, channels = 1, bits = 16, format = 1, rate = 48000;
        while (pos + 8 <= bytes.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(bytes, pos, 4);
            var size = BitConverter.ToInt32(bytes, pos + 4);
            var body = pos + 8;
            if (id == "fmt ")
            {
                format = BitConverter.ToUInt16(bytes, body);
                channels = BitConverter.ToUInt16(bytes, body + 2);
                rate = BitConverter.ToInt32(bytes, body + 4);
                bits = BitConverter.ToUInt16(bytes, body + 14);
                if (format == 0xFFFE) format = BitConverter.ToUInt16(bytes, body + 24);
            }
            else if (id == "data")
            {
                var width = bits / 8;
                var n = Math.Min(size, bytes.Length - body) / (width * channels);
                var s = new float[n];
                for (var i = 0; i < n; i++)
                {
                    var at = body + i * width * channels;
                    s[i] = format == 3 ? BitConverter.ToSingle(bytes, at)
                        : bits == 24 ? ((bytes[at] << 8 | bytes[at + 1] << 16 | bytes[at + 2] << 24) >> 8) / 8388608f
                        : BitConverter.ToInt16(bytes, at) / 32768f;
                }
                return (s, rate);
            }
            pos = body + size + (size & 1);
        }
        throw new InvalidDataException("no data chunk");
    }
}
