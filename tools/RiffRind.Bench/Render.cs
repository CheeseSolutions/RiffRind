using System.Security.Cryptography;
using RiffRind.Dsp.Effects;

/// <summary>
/// rrbench render: every built-in effect (but the amp and cab, which need files) through a fixed input at several
/// settings: the defaults, every choice of each choice parameter, the knobs at a quarter and three quarters, and a
/// setting changed halfway through. Prints a hash of each output, so that a refactoring of the DSP can be checked
/// to change no sample (run before and after, compare the listings).
/// </summary>
internal static class RenderCheck
{
    private const int Rate = 48000, Block = 128;

    public static int Run()
    {
        var frames = Rate * 3;
        var input = new float[frames];
        var rng = new Random(7);
        for (var i = 0; i < frames; i++)
        {
            // A plucked note every half second over a quiet noise floor, and a loud strum at 2 s.
            var t = i % (Rate / 2) / (double)Rate;
            input[i] = (float)(Math.Sin(2 * Math.PI * 196 * t) * Math.Exp(-t * 6) * 0.5 + (rng.NextDouble() - 0.5) * 0.01
                + (i > 2 * Rate ? Math.Sin(2 * Math.PI * 82.4 * t) * Math.Exp(-t * 3) * 0.9 : 0));
        }
        foreach (var info in EffectCatalog.All)
        {
            if (info.Resource != ResourceKind.None) continue;
            foreach (var (name, set, change) in Settings(info))
                Console.WriteLine($"{info.Type,-12} {name,-28} {Hash(info.Type, input, set, change)}");
        }
        return 0;
    }

    private static IEnumerable<(string, Action<Effect>, Action<Effect>?)> Settings(EffectInfo info)
    {
        yield return ("defaults", _ => { }, null);
        foreach (var at in new[] { 0.25f, 0.75f })
            yield return ($"knobs at {at}", e => Knobs(e, info, at), null);
        for (var p = 0; p < info.Params.Length; p++)
        {
            var param = info.Params[p];
            if (!param.IsDiscrete) continue;
            var index = p;
            for (var v = param.Min; v <= param.Max; v++)
            {
                var value = v;
                yield return ($"{param.Id}={value}", e => { Knobs(e, info, 0.6f); e.SetParam(index, value); }, null);
            }
        }
        yield return ("change halfway", e => Knobs(e, info, 0.3f), e => Knobs(e, info, 0.8f));
    }

    private static void Knobs(Effect e, EffectInfo info, float at)
    {
        for (var p = 0; p < info.Params.Length; p++)
            if (!info.Params[p].IsDiscrete) e.SetParam(p, info.Params[p].Min + at * (info.Params[p].Max - info.Params[p].Min));
    }

    private static string Hash(string type, float[] input, Action<Effect> set, Action<Effect>? change)
    {
        var e = EffectCatalog.Create(type)!;
        set(e);
        e.SnapParams();
        var chain = new Chain([e]);
        var l = new float[Block];
        var r = new float[Block];
        var sl = new float[Block];
        var sr = new float[Block];
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var o = 0; o + Block <= input.Length; o += Block)
        {
            if (change != null && o == input.Length / 2 / Block * Block) change(e);
            input.AsSpan(o, Block).CopyTo(l);
            chain.Process(l, r, Rate, sl, sr);
            sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(l.AsSpan()));
            sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(r.AsSpan()));
        }
        e.Dispose();
        return Convert.ToHexString(sha.GetHashAndReset())[..16];
    }
}
