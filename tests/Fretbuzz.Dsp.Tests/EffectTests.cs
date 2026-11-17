using Fretbuzz.Dsp.Effects;
using Xunit.Abstractions;

namespace Fretbuzz.Dsp.Tests;

/// <summary>Properties every effect must have, checked over the whole catalog.</summary>
public unsafe class EffectTests(ITestOutputHelper output)
{
    private const float Rate = 48000;
    private const int Block = 64;

    public static TheoryData<string> Types()
    {
        var data = new TheoryData<string>();
        foreach (var info in EffectCatalog.All) data.Add(info.Type);
        return data;
    }

    internal static Effect Make(string type, params (string Id, float Value)[] values)
    {
        var e = EffectCatalog.Create(type)!;
        foreach (var (id, v) in values) e.SetParam(e.Info.IndexOf(id), v);
        e.SnapParams();
        e.SetSampleRate(Rate);
        return e;
    }

    /// <summary>Runs <paramref name="input"/> through the effect in blocks; stereo when the effect makes it (right = copy of left).</summary>
    internal static (float[] L, float[] R) Run(Effect e, float[] input, Action<int>? beforeBlock = null)
    {
        var l = (float[])input.Clone();
        var r = (float[])input.Clone();
        var stereo = e.Info.MakesStereo;
        var dryL = new float[Block];
        var dryR = new float[Block];
        fixed (float* pl = l, pr = r, dl = dryL, dr = dryR)
            for (var o = 0; o < input.Length; o += Block)
            {
                beforeBlock?.Invoke(o);
                e.Run(pl + o, stereo ? pr + o : null, Math.Min(Block, input.Length - o), dl, dr);
            }
        return (l, stereo ? r : l);
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void Processing_does_not_allocate(string type)
    {
        using var e = Make(type);
        var buf = new float[Block];
        var r = new float[Block];
        var dry = new float[Block];
        var dry2 = new float[Block];
        fixed (float* p = buf, pr = r, d = dry, d2 = dry2)
        {
            for (var i = 0; i < 10; i++) e.Run(p, pr, Block, d, d2);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                if (i == 500) e.SetParam(0, e.Info.Params[0].Max);   // ramps too
                if (i == 700) e.Enabled = false;
                if (i == 800) e.Enabled = true;
                e.Run(p, pr, Block, d, d2);
                e.Run(p, null, Block, d, d2);
            }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void Loud_noise_then_silence_stays_finite_and_dies_out(string type)
    {
        using var e = Make(type);
        var rng = new Random(3);
        var x = new float[(int)Rate * 2];
        for (var i = 0; i < x.Length / 4; i++) x[i] = (float)(rng.NextDouble() * 2 - 1);
        var (l, r) = Run(e, x);
        Assert.All(l, v => Assert.True(float.IsFinite(v)));
        Assert.All(r, v => Assert.True(float.IsFinite(v)));
        // Everything but the reverb (2 s decay) and the delay (feedback repeats) is silent after 1.5 s of silence.
        if (type is not ("reverb" or "delay")) Assert.True(Measure.Rms(l.AsSpan(l.Length - 4800)) < 1e-4, $"tail rms {Measure.Rms(l.AsSpan(l.Length - 4800))}");
    }

    public static TheoryData<string, string> ContinuousParams()
    {
        var data = new TheoryData<string, string>();
        foreach (var info in EffectCatalog.All)
            foreach (var p in info.Params)
                if (!p.IsDiscrete) data.Add(info.Type, p.Id);
        return data;
    }

    [Theory]
    [MemberData(nameof(ContinuousParams))]
    public void Jumping_a_parameter_from_min_to_max_does_not_click(string type, string param)
    {
        var info = EffectCatalog.Find(type)!;
        var p = info.Params[info.IndexOf(param)];
        // Steady state at min and at max, then the jump: the jump may not produce a step larger than either.
        var x = Measure.Sine(220, Rate, (int)Rate, 0.3);
        double Steady(float v)
        {
            using var e = Make(type, (param, v));
            var (l, r) = Run(e, x);
            return Math.Max(Measure.MaxStep(l.AsSpan(24000)), Measure.MaxStep(r.AsSpan(24000)));
        }
        var limit = Math.Max(Steady(p.Min), Steady(p.Max));
        using var jumping = Make(type, (param, p.Min));
        var (jl, jr) = Run(jumping, x, o => { if (o == 24000) jumping.SetParam(info.IndexOf(param), p.Max); });
        var step = Math.Max(Measure.MaxStep(jl.AsSpan(23000, 12000)), Measure.MaxStep(jr.AsSpan(23000, 12000)));
        Assert.True(step <= limit * 1.25 + 0.005, $"{type}.{param}: step {step:F4} during the change vs {limit:F4} steady");
    }

    [Theory]
    [MemberData(nameof(Types))]
    public void Bypass_and_discrete_switches_do_not_click(string type)
    {
        var x = Measure.Sine(220, Rate, (int)Rate * 2, 0.3);
        using var e = Make(type);
        var (steadyL, _) = Run(Make(type), x);
        var limit = Math.Max(Measure.MaxStep(steadyL.AsSpan(4800)), Measure.MaxStep(x));
        var discrete = e.Info.Params.Select((p, i) => (p, i)).Where(t => t.p.IsDiscrete).ToList();
        var (l, r) = Run(e, x, o =>
        {
            if (o == 19200) e.Enabled = false;
            if (o == 38400) e.Enabled = true;
            if (o == 57600) foreach (var (p, i) in discrete) e.SetParam(i, p.Max);
            if (o == 76800) foreach (var (p, i) in discrete) e.SetParam(i, p.Min);
        });
        var step = Math.Max(Measure.MaxStep(l.AsSpan(4800)), Measure.MaxStep(r.AsSpan(4800)));
        output.WriteLine($"{type}: max step {step:F4}, steady {limit:F4}");
        Assert.True(step <= limit * 1.25 + 0.005, $"{type}: step {step:F4} vs {limit:F4}");
    }
}
