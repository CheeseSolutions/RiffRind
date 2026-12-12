using System.Numerics.Tensors;
using RiffRind.Dsp.Nam;
using RiffRind.Dsp.Primitives;
using RiffRind.Dsp.Resampling;
using RiffRind.Dsp.Spectral;

namespace RiffRind.Dsp.Effects;

/// <summary>
/// Amp: a Neural Amp Modeler capture (.nam). Mono: a stereo signal is summed first (place stereo effects after it).
/// </summary>
public sealed class Amp : Effect
{
    public static readonly EffectInfo Type = new("amp", "Amp (NAM)", "Amp",
    [
        new("input", "Input", -24, 24, 0, "dB"),
        new("output", "Output", -24, 24, 0, "dB"),
        ParamInfo.Toggle("normalize", "Normalize", on: true),
    ], Resource: ResourceKind.NamModel);
    private const int Input = 0, Output = 1, Normalize = 2;

    /// <summary>NAM's convention: normalize a model's output to this loudness (dB) when it reports its own.</summary>
    public const float TargetLoudnessDb = -18;

    public Amp() : base(Type) { }

    /// <summary>A model ready to run (from <see cref="Prepare"/>), owned by the block once handed over.</summary>
    public sealed class Model : IDisposable
    {
        internal readonly WaveNet Net;
        internal readonly float NormalizeDb;
        internal readonly double Rate;

        internal Model(WaveNet net, float normalizeDb, double modelRate) => (Net, NormalizeDb, Rate) = (net, normalizeDb, modelRate);

        public void Dispose() => Net.Dispose();
    }

    protected override System.Type ResourceType => typeof(Model);

    /// <summary>Builds the resource for a model (see <see cref="Effect.SetResource"/>). Control thread; takes a while.</summary>
    public static Model Prepare(NamModel model)
    {
        var normalize = model.Loudness is { } loudness ? TargetLoudnessDb - (float)loudness : 0;
        return new Model(new WaveNet(model), normalize, model.SampleRate);
    }

    /// <summary>The model's rate differs from the device's (it should be resampled; it runs as is for now).</summary>
    public bool RateMismatch => Resource<Model>() is { } m && SampleRate > 0 && Math.Abs(m.Rate - SampleRate) > 1;

    // Resetting the network would prewarm it (thousands of samples): far too slow for the audio thread, and the
    // network settles by itself. So Reset keeps its state.
    public override void Reset() { }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var model = Resource<Model>();
        Span<float> x = stackalloc float[frames];
        for (var i = 0; i < frames; i++)
        {
            var v = stereo ? 0.5f * (left[i] + right[i]) : left[i];
            x[i] = v * DbToGain(P(Input).Next());
        }
        if (model is not null) model.Net.Process(x, x);
        var norm = model is not null && D(Normalize) == 1 ? model.NormalizeDb : 0;
        for (var i = 0; i < frames; i++)
        {
            var y = x[i] * DbToGain(P(Output).Next() + norm);
            left[i] = y;
            if (stereo) right[i] = y;
        }
    }
}

/// <summary>
/// Cabinet: convolution with an impulse response (.wav), resampled to the device rate and normalized to unit energy.
/// Zero added latency when the host block is a multiple of 8 frames.
/// </summary>
public sealed class Cab : Effect
{
    public static readonly EffectInfo Type = new("cab", "Cabinet (IR)", "Amp",
    [
        new("level", "Level", -24, 24, 0, "dB"),
        new("lowcut", "Low cut", 20, 300, 20, "Hz", ParamCurve.Log),
        new("highcut", "High cut", 2000, 20000, 20000, "Hz", ParamCurve.Log),
    ], Resource: ResourceKind.ImpulseResponse);
    private const int Level = 0, LowCut = 1, HighCut = 2;

    /// <summary>Longer IRs are cut (they're rooms, not cabinets).</summary>
    public const double MaxSeconds = 2;
    private static readonly int[] Partitions = [64, 32, 16, 8];

    private Svf _lowCut, _highCut;
    private readonly Svf.State[] _filters = new Svf.State[4];

    public Cab() : base(Type) { }

    protected override System.Type ResourceType => typeof(Ir);

    /// <summary>
    /// An IR prepared for one rate (from <see cref="Prepare"/>): a convolver per partition size and channel, plus a
    /// FIFO for odd blocks. Owned by the block once handed over.
    /// </summary>
    public sealed class Ir : IDisposable
    {
        internal readonly Convolver[,] Conv; // [partition index, channel]
        internal readonly float Rate;
        internal readonly NativeBuffer Fifo; // [2 channels][in 8 | out 8]
        internal int FifoFill;
        internal int Active = -1;           // partition index in use
        private readonly NativeArena _memory = new();

        internal Ir(float[] impulse, float rate)
        {
            Rate = rate;
            Conv = new Convolver[Partitions.Length, 2];
            for (var p = 0; p < Partitions.Length; p++)
                for (var c = 0; c < 2; c++) Conv[p, c] = new Convolver(impulse, Partitions[p]);
            Fifo = _memory.Floats(32);
        }

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var c in Conv) c.Dispose();
            _memory.Dispose();
        }
    }

    /// <summary>
    /// Builds the resource for an impulse response (mono, at <paramref name="rate"/>) at the device's
    /// <paramref name="sampleRate"/> (see <see cref="Effect.SetResource"/>). Control thread. Throws
    /// <see cref="InvalidDataException"/> for an empty or silent IR.
    /// </summary>
    public static Ir Prepare(ReadOnlySpan<float> samples, double rate, float sampleRate)
    {
        var ir = SincResampler.Resample(samples[..Math.Min(samples.Length, (int)(rate * MaxSeconds))], rate, sampleRate);
        if (ir.Length == 0) throw new InvalidDataException("empty impulse response");
        var norm = TensorPrimitives.Norm<float>(ir);
        if (norm <= 1e-10f) throw new InvalidDataException("silent impulse response");
        TensorPrimitives.Divide(ir, norm, ir);
        return new Ir(ir, sampleRate);
    }

    /// <summary>Whole host blocks: the partition size must divide them.</summary>
    protected override int MaxProcessFrames => int.MaxValue;

    public override void Reset()
    {
        System.Array.Clear(_filters);
        if (Resource<Ir>() is { } ir)
        {
            foreach (var c in ir.Conv) c.Reset();
            ir.FifoFill = 0;
            ir.Fifo.Span.Clear();
        }
    }

    protected override void Process(Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        var ir = Resource<Ir>();
        if (ir is not null) Convolve(ir, left, right);

        var lowCut = P(LowCut).Advance(frames);
        var highCut = P(HighCut).Advance(frames);
        var lowOn = lowCut > 20.5f;
        var highOn = highCut < 19900;
        if (lowOn) _lowCut.Highpass(lowCut, 0.7071f, SampleRate);
        if (highOn) _highCut.Lowpass(highCut, 0.7071f, SampleRate);
        for (var i = 0; i < frames; i++)
        {
            var g = DbToGain(P(Level).Next());
            var l = left[i];
            if (lowOn) l = _lowCut.Process(ref _filters[0], l);
            if (highOn) l = _highCut.Process(ref _filters[1], l);
            left[i] = l * g;
            if (!stereo) continue;
            var r = right[i];
            if (lowOn) r = _lowCut.Process(ref _filters[2], r);
            if (highOn) r = _highCut.Process(ref _filters[3], r);
            right[i] = r * g;
        }
    }

    private static void Convolve(Ir ir, Span<float> left, Span<float> right)
    {
        var frames = left.Length;
        var channels = right.IsEmpty ? 1 : 2;
        var p = 0;
        while (p < Partitions.Length && frames % Partitions[p] != 0) p++;
        var fifo = p == Partitions.Length;
        if (fifo) p = Partitions.Length - 1;  // 8-frame partitions behind a FIFO (8 frames of latency)
        if (p != ir.Active)
        {
            foreach (var c in ir.Conv) c.Reset();
            ir.Active = p;
            ir.FifoFill = 0;
        }
        for (var ch = 0; ch < channels; ch++)
        {
            var x = ch == 0 ? left : right;
            var conv = ir.Conv[p, ch];
            if (!fifo)
            {
                for (var o = 0; o < frames; o += conv.BlockSize)
                {
                    var b = x.Slice(o, conv.BlockSize);
                    conv.Process(b, b);
                }
                continue;
            }
            // FIFO: collect 8 in, convolve, play out 8 frames later.
            var inBuf = ir.Fifo.Slice(ch * 16, 8);
            var outBuf = ir.Fifo.Slice(ch * 16 + 8, 8);
            var fill = ir.FifoFill;
            for (var i = 0; i < frames; i++)
            {
                inBuf[fill] = x[i];
                x[i] = outBuf[fill];
                if (++fill == 8)
                {
                    conv.Process(inBuf, outBuf);
                    fill = 0;
                }
            }
            if (ch == channels - 1) ir.FifoFill = fill;
        }
    }
}
