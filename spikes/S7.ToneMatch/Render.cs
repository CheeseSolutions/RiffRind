using Fretbuzz.Dsp.Effects;

/// <summary>A block of a chain under test: a built-in effect type and its parameter values (others at their defaults).</summary>
sealed record Block(string Type, Dictionary<string, float> P)
{
    public static Block Of(string type, params (string Id, float Value)[] values) => new(type, values.ToDictionary(v => v.Id, v => v.Value));
    public Block With(string id, float value) => new(Type, new Dictionary<string, float>(P) { [id] = value });
    public float Get(string id) => P.TryGetValue(id, out var v) ? v : EffectCatalog.Find(Type)!.Params[EffectCatalog.Find(Type)!.IndexOf(id)].Default;

    public override string ToString()
    {
        var info = EffectCatalog.Find(Type)!;
        var values = P.Select(p =>
        {
            var param = info.Params[info.IndexOf(p.Key)];
            return param.Choices is { } c ? $"{param.Name} {c[(int)p.Value]}" : $"{param.Name} {p.Value:0.##}{(param.Unit.Length > 0 ? " " + param.Unit : "")}";
        });
        return $"{info.Name} ({string.Join(", ", values)})";
    }
}

/// <summary>Runs chains of the built-in effects offline, as the engine would (blocks of 128 frames at 48 kHz).</summary>
static class Render
{
    public const int Rate = 48000;

    /// <summary>The chain over a signal (<paramref name="right"/> null: mono so far). Stereo once a block makes it so.</summary>
    public static (float[] L, float[]? R) Run(IEnumerable<Block> chain, float[] left, float[]? right = null)
    {
        var l = (float[])left.Clone();
        var r = (float[]?)right?.Clone();
        const int block = 128;
        var dryL = new float[block];
        var dryR = new float[block];
        foreach (var b in chain)
        {
            using var e = EffectCatalog.Create(b.Type) ?? throw new ArgumentException($"no effect \"{b.Type}\"");
            foreach (var (id, value) in b.P)
            {
                var index = e.Info.IndexOf(id);
                if (index < 0) throw new ArgumentException($"{b.Type} has no \"{id}\"");
                e.SetParam(index, value);
            }
            e.SnapParams();
            e.SetSampleRate(Rate);
            if (r is null && e.Info.MakesStereo) r = (float[])l.Clone();
            for (var o = 0; o < l.Length; o += block)
            {
                var n = Math.Min(block, l.Length - o);
                e.Run(l.AsSpan(o, n), r is null ? default : r.AsSpan(o, n), dryL, dryR);
            }
        }
        return (l, r);
    }

    public static float[] Mid((float[] L, float[]? R) s)
    {
        if (s.R is null) return s.L;
        var m = new float[s.L.Length];
        for (var i = 0; i < m.Length; i++) m[i] = 0.5f * (s.L[i] + s.R[i]);
        return m;
    }

    public static double RmsDb(ReadOnlySpan<float> x)
    {
        double s = 0;
        foreach (var v in x) s += v * v;
        return 10 * Math.Log10(s / Math.Max(1, x.Length) + 1e-20);
    }
}
