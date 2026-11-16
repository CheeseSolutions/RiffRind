using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Fretbuzz.Dsp.Nam;

/// <summary>
/// Real-time inference of a NAM WaveNet (A1), equivalent to NeuralAmpModelerCore's <c>nam::wavenet::WaveNet</c>.
///
/// Layout: frame-major (each frame is a column of channels), channels padded to a multiple of 8 so a frame is one to
/// four AVX vectors. Each layer processes the whole block before the next one (weights stay in L1). The history a
/// dilated convolution looks back into is a linear buffer that's rewound (its tail copied to the front) when full,
/// so no index is wrapped per sample. All memory is native and allocated up front: <see cref="Process"/> doesn't
/// allocate. Not thread-safe: one audio thread.
/// </summary>
public sealed unsafe class WaveNet : IDisposable
{
    public const int MaxBlock = 256;
    private const int Lanes = 8;
    private const int MaxVectors = 4; // up to 32 channels

    private readonly Array[] _arrays;
    private readonly float _headScale;
    private readonly List<nint> _allocations = [];
    private readonly float* _cond;     // the input block (condition), MaxBlock
    private readonly float* _frame;    // one activated frame (scratch for the 1x1), MaxVectors * Lanes
    private int _pos;                  // write position in every history buffer (frames)
    private readonly int _maxLookback, _capacity;

    public int ReceptiveField { get; }
    public double SampleRate { get; }

    private sealed class Layer
    {
        public int Dilation;
        public float* Conv;     // [K][Cin][P] (column vectors over the output rows)
        public float* ConvBias; // [P]
        public float* Mixin;    // [P] (condition size 1)
        public float* Out1x1;   // [C][P]
        public float* Out1x1Bias; // [P]
        public float* History;  // this layer's input, [capacity][P]
    }

    private sealed class Array
    {
        public int Channels, Padded, InputSize, HeadSize, HeadPadded, Kernel;
        public Activation Activation;
        public float* Rechannel;   // [Cin][P]
        public Layer[] Layers = [];
        public float* Head;        // [C][HeadP]
        public float* HeadBias;    // [HeadP] or null
        public float* HeadAcc;     // [MaxBlock][P]: Σ activations over the layers (+ the previous array's head)
        public float* HeadOut;     // [MaxBlock][HeadP]
        public float* Output;      // [MaxBlock][P]: the last layer's residual output
    }

    private enum Activation { Tanh, ReLU, Hardtanh, Sigmoid }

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

        _maxLookback = specs.Max(s => (s.KernelSize - 1) * s.Dilations.Max());
        _capacity = _maxLookback + 8 * MaxBlock;
        var receptive = 1;
        for (var a = 0; a < specs.Count; a++)
        {
            var s = specs[a];
            if (s.Gated) throw new NotSupportedException("Gated WaveNet layers are not supported yet.");
            if (s.ConditionSize != 1) throw new NotSupportedException($"condition_size {s.ConditionSize} is not supported.");
            if (a > 0 && s.InputSize != specs[a - 1].Channels) throw new InvalidDataException("Layer array input size doesn't match the previous array's channels.");
            if (a > 0 && s.Channels != specs[a - 1].HeadSize) throw new InvalidDataException("Layer array channels don't match the previous array's head size.");
            if (a == 0 && s.InputSize != 1) throw new NotSupportedException("Only mono input is supported.");
            var p = Pad(s.Channels);
            if (p > MaxVectors * Lanes) throw new NotSupportedException($"{s.Channels} channels (max {MaxVectors * Lanes}).");
            var hp = Pad(s.HeadSize);
            var arr = new Array
            {
                Channels = s.Channels, Padded = p, InputSize = s.InputSize, HeadSize = s.HeadSize, HeadPadded = hp,
                Kernel = s.KernelSize,
                Activation = s.Activation switch
                {
                    "Tanh" => Activation.Tanh,
                    "ReLU" => Activation.ReLU,
                    "Hardtanh" => Activation.Hardtanh,
                    "Sigmoid" => Activation.Sigmoid,
                    _ => throw new NotSupportedException($"Activation \"{s.Activation}\" is not supported yet."),
                },
            };

            // Weight order (NeuralAmpModelerCore): rechannel (1x1, no bias), then per layer: dilated conv
            // [out][in][k] + bias, input mixin [out][cond], 1x1 [out][in] + bias; then the head [out][in] (+ bias).
            arr.Rechannel = Alloc(s.InputSize * p);
            for (var i = 0; i < s.Channels; i++)
                for (var j = 0; j < s.InputSize; j++) arr.Rechannel[j * p + i] = Next();

            arr.Layers = new Layer[s.Dilations.Length];
            for (var l = 0; l < s.Dilations.Length; l++)
            {
                var layer = new Layer { Dilation = s.Dilations[l] };
                var k = s.KernelSize;
                layer.Conv = Alloc(k * s.Channels * p);
                for (var i = 0; i < s.Channels; i++)
                    for (var j = 0; j < s.Channels; j++)
                        for (var t = 0; t < k; t++) layer.Conv[(t * s.Channels + j) * p + i] = Next();
                layer.ConvBias = Alloc(p);
                for (var i = 0; i < s.Channels; i++) layer.ConvBias[i] = Next();
                layer.Mixin = Alloc(p);
                for (var i = 0; i < s.Channels; i++) layer.Mixin[i] = Next();
                layer.Out1x1 = Alloc(s.Channels * p);
                for (var i = 0; i < s.Channels; i++)
                    for (var j = 0; j < s.Channels; j++) layer.Out1x1[j * p + i] = Next();
                layer.Out1x1Bias = Alloc(p);
                for (var i = 0; i < s.Channels; i++) layer.Out1x1Bias[i] = Next();
                layer.History = Alloc(_capacity * p);
                arr.Layers[l] = layer;
                receptive += (k - 1) * layer.Dilation;
            }

            arr.Head = Alloc(s.Channels * hp);
            for (var i = 0; i < s.HeadSize; i++)
                for (var j = 0; j < s.Channels; j++) arr.Head[j * hp + i] = Next();
            if (s.HeadBias)
            {
                arr.HeadBias = Alloc(hp);
                for (var i = 0; i < s.HeadSize; i++) arr.HeadBias[i] = Next();
            }
            arr.HeadAcc = Alloc(MaxBlock * p);
            arr.HeadOut = Alloc(MaxBlock * hp);
            arr.Output = Alloc(MaxBlock * p);
            _arrays[a] = arr;
        }
        _headScale = Next();
        if (at != w.Length) throw new InvalidDataException($"The model has {w.Length} weights; the architecture uses {at}.");
        if (specs[^1].HeadSize != 1) throw new NotSupportedException("Only mono output is supported.");

        _cond = Alloc(MaxBlock);
        _frame = Alloc(MaxVectors * Lanes);
        ReceptiveField = receptive;
        Reset();
    }

    private static int Pad(int channels) => (channels + Lanes - 1) / Lanes * Lanes;

    private float* Alloc(int floats)
    {
        var p = (float*)NativeMemory.AlignedAlloc((nuint)(Math.Max(floats, Lanes) * sizeof(float)), 64);
        new Span<float>(p, Math.Max(floats, Lanes)).Clear();
        _allocations.Add((nint)p);
        return p;
    }

    /// <summary>Clears the state and prewarms on silence, like NAM: the output starts at the model's resting point.</summary>
    public void Reset()
    {
        foreach (var arr in _arrays)
            foreach (var layer in arr.Layers) new Span<float>(layer.History, _capacity * arr.Padded).Clear();
        _pos = _maxLookback;
        var silence = stackalloc float[MaxBlock];
        var sink = stackalloc float[MaxBlock];
        new Span<float>(silence, MaxBlock).Clear();
        for (var left = ReceptiveField; left > 0; left -= MaxBlock) Process(silence, sink, Math.Min(left, MaxBlock));
    }

    /// <summary>Processes <paramref name="frames"/> samples (any count; split into blocks of at most <see cref="MaxBlock"/>).</summary>
    public void Process(float* input, float* output, int frames)
    {
        for (var o = 0; o < frames; o += MaxBlock)
            ProcessBlock(input + o, output + o, Math.Min(MaxBlock, frames - o));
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
                for (var t = 0; t < n; t++) Axpy(first + t * p, arr.Rechannel, _cond[t], p, set: true);
            else
            {
                var prev = _arrays[a - 1];
                for (var t = 0; t < n; t++)
                    MatVec(first + t * p, arr.Rechannel, prev.Output + t * prev.Padded, arr.InputSize, p, null);
            }
            if (a == 0) new Span<float>(arr.HeadAcc, n * p).Clear();
            else Buffer.MemoryCopy(_arrays[a - 1].HeadOut, arr.HeadAcc, n * p * sizeof(float), n * p * sizeof(float));

            for (var l = 0; l < arr.Layers.Length; l++)
            {
                var layer = arr.Layers[l];
                var next = l + 1 < arr.Layers.Length ? arr.Layers[l + 1].History + (long)_pos * p : arr.Output;
                var needOutput = !(a == _arrays.Length - 1 && l == arr.Layers.Length - 1); // nothing reads the very last residual
                RunLayer(arr, layer, n, next, needOutput);
            }

            for (var t = 0; t < n; t++)
                MatVec(arr.HeadOut + t * arr.HeadPadded, arr.Head, arr.HeadAcc + t * p, arr.Channels, arr.HeadPadded, arr.HeadBias);
        }

        var last = _arrays[^1];
        for (var t = 0; t < n; t++) output[t] = _headScale * last.HeadOut[t * last.HeadPadded];
        _pos += n;
    }

    /// <summary>Copies each history's lookback to the front so the next blocks fit.</summary>
    private void Rewind()
    {
        foreach (var arr in _arrays)
            foreach (var layer in arr.Layers)
            {
                var keep = (arr.Kernel - 1) * layer.Dilation;
                var bytes = (long)keep * arr.Padded * sizeof(float);
                Buffer.MemoryCopy(layer.History + (long)(_pos - keep) * arr.Padded, layer.History + (long)(_maxLookback - keep) * arr.Padded, bytes, bytes);
            }
        _pos = _maxLookback;
    }

    /// <summary>
    /// One layer over the block: z = act(bias + Σ_k W_k · x[t − (K−1−k)·d] + mixin · cond[t]); head += z;
    /// next[t] = x[t] + W1x1 · z + b1x1.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void RunLayer(Array arr, Layer layer, int n, float* next, bool needOutput)
    {
        var p = arr.Padded;
        var nv = p / Lanes;
        var c = arr.Channels;
        var k = arr.Kernel;
        var d = layer.Dilation;
        var hist = layer.History + (long)_pos * p;
        var z = _frame;
        for (var t = 0; t < n; t++)
        {
            // Dilated causal convolution + input mixin.
            var acc0 = Vector256.Load(layer.ConvBias);
            var acc1 = nv > 1 ? Vector256.Load(layer.ConvBias + 8) : default;
            var acc2 = nv > 2 ? Vector256.Load(layer.ConvBias + 16) : default;
            var acc3 = nv > 3 ? Vector256.Load(layer.ConvBias + 24) : default;
            for (var tap = 0; tap < k; tap++)
            {
                var x = hist + (long)(t - (k - 1 - tap) * d) * p;
                var wcol = layer.Conv + tap * c * p;
                for (var j = 0; j < c; j++, wcol += p)
                {
                    var s = Vector256.Create(x[j]);
                    acc0 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol), s, acc0);
                    if (nv > 1) acc1 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 8), s, acc1);
                    if (nv > 2) acc2 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 16), s, acc2);
                    if (nv > 3) acc3 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 24), s, acc3);
                }
            }
            var cond = Vector256.Create(_cond[t]);
            acc0 = Vector256.FusedMultiplyAdd(Vector256.Load(layer.Mixin), cond, acc0);
            if (nv > 1) acc1 = Vector256.FusedMultiplyAdd(Vector256.Load(layer.Mixin + 8), cond, acc1);
            if (nv > 2) acc2 = Vector256.FusedMultiplyAdd(Vector256.Load(layer.Mixin + 16), cond, acc2);
            if (nv > 3) acc3 = Vector256.FusedMultiplyAdd(Vector256.Load(layer.Mixin + 24), cond, acc3);

            // Activation (padded rows stay 0: their weights and biases are 0 and act(0) = 0 for these activations
            // except Sigmoid, which is masked below), accumulate into the head.
            acc0 = Activate(acc0, arr.Activation);
            acc1 = Activate(acc1, arr.Activation);
            acc2 = Activate(acc2, arr.Activation);
            acc3 = Activate(acc3, arr.Activation);
            var head = arr.HeadAcc + t * p;
            Vector256.Store(acc0, z);
            (Vector256.Load(head) + acc0).Store(head);
            if (nv > 1) { Vector256.Store(acc1, z + 8); (Vector256.Load(head + 8) + acc1).Store(head + 8); }
            if (nv > 2) { Vector256.Store(acc2, z + 16); (Vector256.Load(head + 16) + acc2).Store(head + 16); }
            if (nv > 3) { Vector256.Store(acc3, z + 24); (Vector256.Load(head + 24) + acc3).Store(head + 24); }
            if (arr.Activation == Activation.Sigmoid) MaskPadding(head, z, c, p);

            if (!needOutput) continue;
            // Residual output: x[t] + W1x1 · z + b.
            var xt = hist + (long)t * p;
            var o0 = Vector256.Load(xt) + Vector256.Load(layer.Out1x1Bias);
            var o1 = nv > 1 ? Vector256.Load(xt + 8) + Vector256.Load(layer.Out1x1Bias + 8) : default;
            var o2 = nv > 2 ? Vector256.Load(xt + 16) + Vector256.Load(layer.Out1x1Bias + 16) : default;
            var o3 = nv > 3 ? Vector256.Load(xt + 24) + Vector256.Load(layer.Out1x1Bias + 24) : default;
            var w1 = layer.Out1x1;
            for (var j = 0; j < c; j++, w1 += p)
            {
                var s = Vector256.Create(z[j]);
                o0 = Vector256.FusedMultiplyAdd(Vector256.Load(w1), s, o0);
                if (nv > 1) o1 = Vector256.FusedMultiplyAdd(Vector256.Load(w1 + 8), s, o1);
                if (nv > 2) o2 = Vector256.FusedMultiplyAdd(Vector256.Load(w1 + 16), s, o2);
                if (nv > 3) o3 = Vector256.FusedMultiplyAdd(Vector256.Load(w1 + 24), s, o3);
            }
            var dst = next + (long)t * p;
            o0.Store(dst);
            if (nv > 1) o1.Store(dst + 8);
            if (nv > 2) o2.Store(dst + 16);
            if (nv > 3) o3.Store(dst + 24);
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

    /// <summary>y = W · x (+ bias), W stored as column vectors of <paramref name="rows"/> floats.</summary>
    private static void MatVec(float* y, float* w, float* x, int columns, int rows, float* bias)
    {
        for (var v = 0; v < rows; v += Lanes)
        {
            var acc = bias != null ? Vector256.Load(bias + v) : Vector256<float>.Zero;
            for (var j = 0; j < columns; j++)
                acc = Vector256.FusedMultiplyAdd(Vector256.Load(w + j * rows + v), Vector256.Create(x[j]), acc);
            acc.Store(y + v);
        }
    }

    /// <summary>y = w · s (one input channel).</summary>
    private static void Axpy(float* y, float* w, float s, int rows, bool set)
    {
        var sv = Vector256.Create(s);
        for (var v = 0; v < rows; v += Lanes)
            (set ? Vector256.Load(w + v) * sv : Vector256.FusedMultiplyAdd(Vector256.Load(w + v), sv, Vector256.Load(y + v))).Store(y + v);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Activate(Vector256<float> x, Activation activation) => activation switch
    {
        Activation.Tanh => Tanh(x),
        Activation.ReLU => Vector256.Max(x, Vector256<float>.Zero),
        Activation.Hardtanh => Vector256.Clamp(x, Vector256.Create(-1f), Vector256.Create(1f)),
        _ => Vector256.Create(1f) / (Vector256.Create(1f) + Vector256.Exp(-x)),
    };

    /// <summary>
    /// tanh with a [9/8] rational minimax approximation (the coefficients Eigen uses for float, a couple of ulps).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> Tanh(Vector256<float> a)
    {
        var x = Vector256.Clamp(a, Vector256.Create(-8.01773357391357422f), Vector256.Create(8.01773357391357422f));
        var x2 = x * x;
        var p = Vector256.FusedMultiplyAdd(Vector256.Create(1.394553628e-8f), x2, Vector256.Create(2.102733560e-5f));
        p = Vector256.FusedMultiplyAdd(p, x2, Vector256.Create(3.520756727e-3f));
        p = Vector256.FusedMultiplyAdd(p, x2, Vector256.Create(1.340216100e-1f));
        var q = Vector256.FusedMultiplyAdd(Vector256.Create(8.015776984e-7f), x2, Vector256.Create(3.326951409e-4f));
        q = Vector256.FusedMultiplyAdd(q, x2, Vector256.Create(2.597254514e-2f));
        q = Vector256.FusedMultiplyAdd(q, x2, Vector256.Create(4.673548340e-1f));
        q = Vector256.FusedMultiplyAdd(q, x2, Vector256.Create(1f));
        p = Vector256.FusedMultiplyAdd(x2 * x, p, x);
        return p / q;
    }

    public void Dispose()
    {
        foreach (var p in _allocations) NativeMemory.AlignedFree((void*)p);
        _allocations.Clear();
    }
}
