using System.Runtime.CompilerServices;
using RiffRind.Dsp.Primitives;
using RiffRind.Dsp.Simd;

namespace RiffRind.Dsp.Nam;

/// <summary>
/// Real-time inference of a NAM WaveNet (A1 and A2), equivalent to NeuralAmpModelerCore's <c>nam::wavenet::WaveNet</c>.
///
/// Layout: frame-major (each frame is a column of channels), channels padded to a multiple of <see cref="Frames.Lanes"/>
/// so a frame fits an <see cref="IFrame{TSelf}"/> (Dsp.Simd holds the vector arithmetic; this class only NAM's). Each layer processes the whole block before the next one (weights stay in L1). The history a
/// dilated convolution looks back into is a linear buffer that's rewound (its tail copied to the front) when full,
/// so no index is wrapped per sample. All memory is native (<see cref="NativeArena"/> says why) and allocated up front: <see cref="Process"/> doesn't
/// allocate. The kernels inside index raw pointers into that memory (a layer is a dozen buffers addressed by frame and
/// lane); the public surface is spans. Not thread-safe: one audio thread.
/// </summary>
public sealed unsafe class WaveNet : IDisposable
{
    public const int MaxBlock = 256;

    private readonly Array[] _arrays;
    private readonly float _headScale;
    private readonly NativeArena _memory = new();
    private readonly float* _cond;     // the input block (condition), MaxBlock
    private readonly float* _frame;    // one activated frame (scratch for the 1x1), Frames.MaxWidth
    private int _pos;                  // write position in every history buffer (frames)
    private readonly int _maxLookback, _capacity;

    public int ReceptiveField { get; }
    public double SampleRate { get; }

    private sealed class Layer
    {
        public int Dilation, Kernel;
        public Activation Activation;
        public float Slope;     // LeakyReLU
        public float* Conv;     // [K][Cin][P] (column vectors over the output rows)
        public float* ConvBias; // [P]
        public float* Mixin;    // [P] (condition size 1)
        public float* Out1x1;   // [C][P], null when the layer has no 1x1 (residual = input)
        public float* Out1x1Bias; // [P]
        public float* History;  // this layer's input, [capacity][P]
    }

    private sealed class Array
    {
        public int Channels, Padded, InputSize, HeadSize, HeadPadded, HeadKernel, HeadDilation;
        public float* Rechannel;   // [Cin][P]
        public Layer[] Layers = [];
        public float* Head;        // [K][C][HeadP]: a causal convolution (A1: K = 1)
        public float* HeadBias;    // [HeadP] or null
        public float* HeadAcc;     // history [capacity][P]: Σ activations over the layers (+ the previous array's head)
        public float* HeadOut;     // [MaxBlock][HeadP]
        public float* Output;      // [MaxBlock][P]: the last layer's residual output
    }

    private enum Activation { Tanh, ReLU, Hardtanh, Sigmoid, LeakyReLU }

    private static (Activation, float) ParseActivation(NamActivation a) => a.Type switch
    {
        "Tanh" => (Activation.Tanh, 0),
        "ReLU" => (Activation.ReLU, 0),
        "Hardtanh" => (Activation.Hardtanh, 0),
        "Sigmoid" => (Activation.Sigmoid, 0),
        "LeakyReLU" => (Activation.LeakyReLU, a.NegativeSlope),
        _ => throw new NotSupportedException($"Activation \"{a.Type}\" is not supported yet."),
    };

    public WaveNet(NamModel model)
    {
        SampleRate = model.SampleRate;
        var specs = model.LayerArrays;
        if (specs.Count == 0) throw new NotSupportedException("WaveNet without layers.");
        _arrays = new Array[specs.Count];
        var w = model.Weights;
        var at = 0;
        float Next()
        {
            if (at >= w.Length) throw new InvalidDataException($"The model has {w.Length} weights; the architecture needs more.");
            return w[at++];
        }

        _maxLookback = specs.Max(s => Math.Max(s.KernelSizes.Zip(s.Dilations, (k, d) => (k - 1) * d).Max(),
            (s.HeadKernel - 1) * s.HeadDilation));
        _capacity = _maxLookback + 8 * MaxBlock;
        var receptive = 1;
        for (var a = 0; a < specs.Count; a++)
        {
            var s = specs[a];
            if (s.ConditionSize != 1) throw new NotSupportedException($"condition_size {s.ConditionSize} is not supported.");
            if (a > 0 && s.InputSize != specs[a - 1].Channels) throw new InvalidDataException("Layer array input size doesn't match the previous array's channels.");
            if (a > 0 && s.Channels != specs[a - 1].HeadSize) throw new InvalidDataException("Layer array channels don't match the previous array's head size.");
            if (a == 0 && s.InputSize != 1) throw new NotSupportedException("Only mono input is supported.");
            var p = Pad(s.Channels);
            if (p > Frames.MaxWidth) throw new NotSupportedException($"{s.Channels} channels (max {Frames.MaxWidth}).");
            var hp = Pad(s.HeadSize);
            var arr = new Array
            {
                Channels = s.Channels,
                Padded = p,
                InputSize = s.InputSize,
                HeadSize = s.HeadSize,
                HeadPadded = hp,
                HeadKernel = s.HeadKernel,
                HeadDilation = s.HeadDilation,
            };

            // Weight order (NeuralAmpModelerCore): rechannel (1x1, no bias), then per layer: dilated conv
            // [out][in][k] + bias, input mixin [out][cond], 1x1 [out][in] + bias (if active); then the head
            // convolution [out][in][k] (+ bias).
            arr.Rechannel = Alloc(s.InputSize * p);
            for (var i = 0; i < s.Channels; i++)
                for (var j = 0; j < s.InputSize; j++) arr.Rechannel[j * p + i] = Next();

            arr.Layers = new Layer[s.Dilations.Length];
            for (var l = 0; l < s.Dilations.Length; l++)
            {
                var (activation, slope) = ParseActivation(s.Activations[l]);
                var layer = new Layer { Dilation = s.Dilations[l], Kernel = s.KernelSizes[l], Activation = activation, Slope = slope };
                var k = layer.Kernel;
                layer.Conv = Alloc(k * s.Channels * p);
                for (var i = 0; i < s.Channels; i++)
                {
                    for (var j = 0; j < s.Channels; j++)
                        for (var t = 0; t < k; t++) layer.Conv[(t * s.Channels + j) * p + i] = Next();
                }

                layer.ConvBias = Alloc(p);
                for (var i = 0; i < s.Channels; i++) layer.ConvBias[i] = Next();
                layer.Mixin = Alloc(p);
                for (var i = 0; i < s.Channels; i++) layer.Mixin[i] = Next();
                if (s.Layer1x1)
                {
                    layer.Out1x1 = Alloc(s.Channels * p);
                    for (var i = 0; i < s.Channels; i++)
                        for (var j = 0; j < s.Channels; j++) layer.Out1x1[j * p + i] = Next();
                    layer.Out1x1Bias = Alloc(p);
                    for (var i = 0; i < s.Channels; i++) layer.Out1x1Bias[i] = Next();
                }
                layer.History = Alloc(_capacity * p);
                arr.Layers[l] = layer;
                receptive += (k - 1) * layer.Dilation;
            }

            var hk = s.HeadKernel;
            arr.Head = Alloc(hk * s.Channels * hp);
            for (var i = 0; i < s.HeadSize; i++)
            {
                for (var j = 0; j < s.Channels; j++)
                    for (var t = 0; t < hk; t++) arr.Head[(t * s.Channels + j) * hp + i] = Next();
            }

            receptive += (hk - 1) * s.HeadDilation;
            if (s.HeadBias)
            {
                arr.HeadBias = Alloc(hp);
                for (var i = 0; i < s.HeadSize; i++) arr.HeadBias[i] = Next();
            }
            arr.HeadAcc = Alloc(_capacity * p);
            arr.HeadOut = Alloc(MaxBlock * hp);
            arr.Output = Alloc(MaxBlock * p);
            _arrays[a] = arr;
        }
        _headScale = Next();
        if (at != w.Length) throw new InvalidDataException($"The model has {w.Length} weights; the architecture uses {at}.");
        if (specs[^1].HeadSize != 1) throw new NotSupportedException("Only mono output is supported.");

        _cond = Alloc(MaxBlock);
        _frame = Alloc(Frames.MaxWidth);
        ReceptiveField = receptive;
        Reset();
    }

    private static int Pad(int channels) => Frames.Pad(channels);

    private float* Alloc(int floats) => _memory.Floats(Math.Max(floats, Frames.Lanes)).Pointer; // at least one whole vector

    /// <summary>Clears the state and prewarms on silence, like NAM: the output starts at the model's resting point.</summary>
    public void Reset()
    {
        foreach (var arr in _arrays)
        {
            foreach (var layer in arr.Layers) new Span<float>(layer.History, _capacity * arr.Padded).Clear();
            new Span<float>(arr.HeadAcc, _capacity * arr.Padded).Clear();
        }
        _pos = _maxLookback;
        Span<float> silence = stackalloc float[MaxBlock], sink = stackalloc float[MaxBlock];
        silence.Clear();
        for (var left = ReceptiveField; left > 0; left -= MaxBlock) Process(silence[..Math.Min(left, MaxBlock)], sink);
    }

    /// <summary>
    /// Processes all of <paramref name="input"/> into the start of <paramref name="output"/> (may be the same
    /// memory); any length, split into blocks of at most <see cref="MaxBlock"/>.
    /// </summary>
    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        var frames = input.Length;
        if (output.Length < frames) throw new ArgumentException("The output is shorter than the input.", nameof(output));
        fixed (float* x = input, y = output)
        {
            for (var o = 0; o < frames; o += MaxBlock)
                ProcessBlock(x + o, y + o, Math.Min(MaxBlock, frames - o));
        }
    }

    private void ProcessBlock(float* input, float* output, int n)
    {
        if (_pos + n > _capacity) Rewind();
        Buffer.MemoryCopy(input, _cond, n * sizeof(float), n * sizeof(float));

        for (var a = 0; a < _arrays.Length; a++)
        {
            var arr = _arrays[a];
            var p = arr.Padded;
            var first = arr.Layers[0].History + (long)_pos * p;

            // Rechannel into the first layer's history; head accumulator from the previous array's head (or zero).
            if (a == 0)
            {
                for (var t = 0; t < n; t++) Frames.Axpy(first + t * p, arr.Rechannel, _cond[t], p, set: true);
            }
            else
            {
                var prev = _arrays[a - 1];
                for (var t = 0; t < n; t++)
                    Frames.MatVec(first + t * p, arr.Rechannel, prev.Output + t * prev.Padded, arr.InputSize, p, null);
            }
            var headAcc = arr.HeadAcc + (long)_pos * p;
            if (a == 0) new Span<float>(headAcc, n * p).Clear();
            else Buffer.MemoryCopy(_arrays[a - 1].HeadOut, headAcc, n * p * sizeof(float), n * p * sizeof(float));

            for (var l = 0; l < arr.Layers.Length; l++)
            {
                var layer = arr.Layers[l];
                var next = l + 1 < arr.Layers.Length ? arr.Layers[l + 1].History + (long)_pos * p : arr.Output;
                var needOutput = !(a == _arrays.Length - 1 && l == arr.Layers.Length - 1); // nothing reads the very last residual
                switch (p)
                {
                    case 8: RunLayer<Frame8>(arr, layer, n, next, needOutput); break;
                    case 16: RunLayer<Frame16>(arr, layer, n, next, needOutput); break;
                    case 24: RunLayer<Frame24>(arr, layer, n, next, needOutput); break;
                    default: RunLayer<Frame32>(arr, layer, n, next, needOutput); break;
                }
            }

            // Head: causal convolution over the accumulator's history (A1: a 1x1).
            var hk = arr.HeadKernel;
            for (var t = 0; t < n; t++)
            {
                var y = arr.HeadOut + t * arr.HeadPadded;
                for (var tap = 0; tap < hk; tap++)
                {
                    Frames.MatVec(y, arr.Head + tap * arr.Channels * arr.HeadPadded, headAcc + (long)(t - (hk - 1 - tap) * arr.HeadDilation) * p,
                        arr.Channels, arr.HeadPadded, arr.HeadBias, accumulate: tap > 0);
                }
            }
        }

        var last = _arrays[^1];
        for (var t = 0; t < n; t++) output[t] = _headScale * last.HeadOut[t * last.HeadPadded];
        _pos += n;
    }

    /// <summary>Copies each history's lookback to the front so the next blocks fit.</summary>
    private void Rewind()
    {
        foreach (var arr in _arrays)
        {
            foreach (var layer in arr.Layers) Keep(layer.History, (layer.Kernel - 1) * layer.Dilation, arr.Padded);
            Keep(arr.HeadAcc, (arr.HeadKernel - 1) * arr.HeadDilation, arr.Padded);
        }
        _pos = _maxLookback;

        void Keep(float* history, int frames, int p)
        {
            var bytes = (long)frames * p * sizeof(float);
            Buffer.MemoryCopy(history + (long)(_pos - frames) * p, history + (long)(_maxLookback - frames) * p, bytes, bytes);
        }
    }

    /// <summary>
    /// One layer over the block: z = act(bias + Σ_k W_k · x[t − (K−1−k)·d] + mixin · cond[t]); head += z;
    /// next[t] = x[t] + W1x1 · z + b1x1. <typeparamref name="TFrame"/> is the array's padded width.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void RunLayer<TFrame>(Array arr, Layer layer, int n, float* next, bool needOutput) where TFrame : struct, IFrame<TFrame>
    {
        var p = arr.Padded;
        var c = arr.Channels;
        var k = layer.Kernel;
        var d = layer.Dilation;
        var hist = layer.History + (long)_pos * p;
        var z = _frame;
        for (var t = 0; t < n; t++)
        {
            // Dilated causal convolution + input mixin.
            var acc = TFrame.Load(layer.ConvBias);
            for (var tap = 0; tap < k; tap++)
            {
                var x = hist + (long)(t - (k - 1 - tap) * d) * p;
                var wcol = layer.Conv + tap * c * p;
                for (var j = 0; j < c; j++, wcol += p) acc = acc.MultiplyAdd(wcol, x[j]);
            }
            acc = acc.MultiplyAdd(layer.Mixin, _cond[t]);

            // Activation (padded rows stay 0: their weights and biases are 0 and act(0) = 0 for these activations
            // except Sigmoid, which is masked below), accumulate into the head.
            acc = layer.Activation switch
            {
                Activation.Tanh => acc.Map(default(LaneOps.Tanh)),
                Activation.LeakyReLU => acc.Map(new LaneOps.LeakyReLU(layer.Slope)),
                Activation.ReLU => acc.Map(default(LaneOps.ReLU)),
                Activation.Hardtanh => acc.Map(default(LaneOps.Hardtanh)),
                _ => acc.Map(default(LaneOps.Sigmoid)),
            };
            var head = arr.HeadAcc + (long)(_pos + t) * p;
            acc.Store(z);
            TFrame.Load(head).Add(acc).Store(head);
            if (layer.Activation == Activation.Sigmoid) MaskPadding(head, z, c, p);

            if (!needOutput) continue;
            // Residual output: x[t] + W1x1 · z + b (or just x[t] without a 1x1).
            var xt = hist + (long)t * p;
            if (layer.Out1x1 == null)
            {
                Buffer.MemoryCopy(xt, next + (long)t * p, p * sizeof(float), p * sizeof(float));
                continue;
            }
            var o = TFrame.Load(xt).Add(TFrame.Load(layer.Out1x1Bias));
            var w1 = layer.Out1x1;
            for (var j = 0; j < c; j++, w1 += p) o = o.MultiplyAdd(w1, z[j]);
            o.Store(next + (long)t * p);
        }
    }

    private static void MaskPadding(float* head, float* z, int c, int p)
    {
        for (var i = c; i < p; i++)
        {
            head[i] -= z[i];
            z[i] = 0;
        }
    }

    public void Dispose()
    {
        _memory.Dispose();
    }
}
