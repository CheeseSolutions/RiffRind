using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace RiffRind.Dsp.Simd;

/// <summary>
/// A column of floats held in registers: one frame of a network layer, its channels padded to a multiple of
/// <see cref="Frames.Lanes"/>. Code generic over <c>TFrame</c> is compiled once per width, so each width's loop keeps its
/// accumulators in registers with no branches over the vector count.
///
/// This is the one place that knows the vector width. It is Vector256 (AVX2 + FMA on x64, ADR 0006): it measured
/// fastest there (<c>rrbench layers</c>; Vector128 2.3× slower at 16 channels, TensorPrimitives per operation 4×).
/// Vector256 isn't hardware-accelerated on ARM64; a NEON build would be a second set of frames with the same surface.
/// </summary>
internal unsafe interface IFrame<TSelf> where TSelf : struct, IFrame<TSelf>
{
    /// <summary>Floats in a frame (padded channels).</summary>
    static abstract int Width { get; }

    /// <summary>Reads a frame (aligned to <see cref="Frames.Lanes"/> floats).</summary>
    static abstract TSelf Load(float* source);

    void Store(float* destination);

    /// <summary>this + <paramref name="column"/> · <paramref name="scalar"/>.</summary>
    TSelf MultiplyAdd(float* column, float scalar);

    TSelf Add(TSelf other);

    /// <summary>An element-wise function on every lane.</summary>
    TSelf Map<TOp>(TOp op) where TOp : struct, ILaneOp;
}

/// <summary>An element-wise function, applied to a vector of <see cref="Frames.Lanes"/> floats.</summary>
internal interface ILaneOp
{
    Vector256<float> Apply(Vector256<float> x);
}

internal static unsafe class Frames
{
    /// <summary>Floats per vector; frames and buffers are padded to a multiple of it.</summary>
    public const int Lanes = 8;

    /// <summary>The widest frame there is.</summary>
    public const int MaxWidth = 4 * Lanes;

    public static int Pad(int count) => (count + Lanes - 1) / Lanes * Lanes;

    /// <summary>
    /// y = W · x (+ bias), or y += W · x. W is stored as <paramref name="columns"/> column vectors of
    /// <paramref name="rows"/> floats (a multiple of <see cref="Lanes"/>); <paramref name="bias"/> may be null.
    /// </summary>
    public static void MatVec(float* y, float* w, float* x, int columns, int rows, float* bias, bool accumulate = false)
    {
        for (var v = 0; v < rows; v += Lanes)
        {
            var acc = accumulate ? Vector256.Load(y + v) : bias != null ? Vector256.Load(bias + v) : Vector256<float>.Zero;
            for (var j = 0; j < columns; j++)
                acc = Vector256.FusedMultiplyAdd(Vector256.Load(w + j * rows + v), Vector256.Create(x[j]), acc);
            acc.Store(y + v);
        }
    }

    /// <summary>y = w · s (<paramref name="set"/>) or y += w · s, over <paramref name="rows"/> floats (a multiple of <see cref="Lanes"/>).</summary>
    public static void Axpy(float* y, float* w, float s, int rows, bool set)
    {
        var sv = Vector256.Create(s);
        for (var v = 0; v < rows; v += Lanes)
            (set ? Vector256.Load(w + v) * sv : Vector256.FusedMultiplyAdd(Vector256.Load(w + v), sv, Vector256.Load(y + v))).Store(y + v);
    }
}

/// <summary>The activations a layer applies (element-wise).</summary>
internal static class LaneOps
{
    public readonly struct Tanh : ILaneOp
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Apply(Vector256<float> x) => RationalTanh(x);
    }

    public readonly struct ReLU : ILaneOp
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Apply(Vector256<float> x) => Vector256.Max(x, Vector256<float>.Zero);
    }

    public readonly struct Hardtanh : ILaneOp
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Apply(Vector256<float> x) => Vector256.Clamp(x, Vector256.Create(-1f), Vector256.Create(1f));
    }

    public readonly struct Sigmoid : ILaneOp
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Apply(Vector256<float> x) => Vector256.Create(1f) / (Vector256.Create(1f) + Vector256.Exp(-x));
    }

    public readonly struct LeakyReLU(float slope) : ILaneOp
    {
        private readonly Vector256<float> _slope = Vector256.Create(slope);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Apply(Vector256<float> x) => Vector256.ConditionalSelect(Vector256.GreaterThan(x, Vector256<float>.Zero), x, x * _slope);
    }

    /// <summary>
    /// tanh with a [9/8] rational minimax approximation (the coefficients Eigen uses for float, a couple of ulps).
    /// TensorPrimitives.Tanh is exact and measured 40 % slower per layer.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<float> RationalTanh(Vector256<float> a)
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

    /// <summary>tanh of one float (the same approximation; tests).</summary>
    public static float RationalTanh(float x) => RationalTanh(Vector256.Create(x)).ToScalar();
}

internal unsafe struct Frame8 : IFrame<Frame8>
{
    private Vector256<float> _a;

    public static int Width => 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Frame8 Load(float* p) => new() { _a = Vector256.Load(p) };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Store(float* p) => _a.Store(p);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame8 MultiplyAdd(float* w, float s) => new() { _a = Vector256.FusedMultiplyAdd(Vector256.Load(w), Vector256.Create(s), _a) };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame8 Add(Frame8 o) => new() { _a = _a + o._a };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame8 Map<TOp>(TOp op) where TOp : struct, ILaneOp => new() { _a = op.Apply(_a) };
}

internal unsafe struct Frame16 : IFrame<Frame16>
{
    private Vector256<float> _a, _b;

    public static int Width => 16;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Frame16 Load(float* p) => new() { _a = Vector256.Load(p), _b = Vector256.Load(p + 8) };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Store(float* p) { _a.Store(p); _b.Store(p + 8); }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame16 MultiplyAdd(float* w, float s)
    {
        var v = Vector256.Create(s);
        return new() { _a = Vector256.FusedMultiplyAdd(Vector256.Load(w), v, _a), _b = Vector256.FusedMultiplyAdd(Vector256.Load(w + 8), v, _b) };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame16 Add(Frame16 o) => new() { _a = _a + o._a, _b = _b + o._b };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame16 Map<TOp>(TOp op) where TOp : struct, ILaneOp => new() { _a = op.Apply(_a), _b = op.Apply(_b) };
}

internal unsafe struct Frame24 : IFrame<Frame24>
{
    private Vector256<float> _a, _b, _c;

    public static int Width => 24;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Frame24 Load(float* p) => new() { _a = Vector256.Load(p), _b = Vector256.Load(p + 8), _c = Vector256.Load(p + 16) };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Store(float* p) { _a.Store(p); _b.Store(p + 8); _c.Store(p + 16); }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame24 MultiplyAdd(float* w, float s)
    {
        var v = Vector256.Create(s);
        return new()
        {
            _a = Vector256.FusedMultiplyAdd(Vector256.Load(w), v, _a),
            _b = Vector256.FusedMultiplyAdd(Vector256.Load(w + 8), v, _b),
            _c = Vector256.FusedMultiplyAdd(Vector256.Load(w + 16), v, _c),
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame24 Add(Frame24 o) => new() { _a = _a + o._a, _b = _b + o._b, _c = _c + o._c };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame24 Map<TOp>(TOp op) where TOp : struct, ILaneOp => new() { _a = op.Apply(_a), _b = op.Apply(_b), _c = op.Apply(_c) };
}

internal unsafe struct Frame32 : IFrame<Frame32>
{
    private Vector256<float> _a, _b, _c, _d;

    public static int Width => 32;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Frame32 Load(float* p) => new()
    {
        _a = Vector256.Load(p),
        _b = Vector256.Load(p + 8),
        _c = Vector256.Load(p + 16),
        _d = Vector256.Load(p + 24),
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void Store(float* p) { _a.Store(p); _b.Store(p + 8); _c.Store(p + 16); _d.Store(p + 24); }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame32 MultiplyAdd(float* w, float s)
    {
        var v = Vector256.Create(s);
        return new()
        {
            _a = Vector256.FusedMultiplyAdd(Vector256.Load(w), v, _a),
            _b = Vector256.FusedMultiplyAdd(Vector256.Load(w + 8), v, _b),
            _c = Vector256.FusedMultiplyAdd(Vector256.Load(w + 16), v, _c),
            _d = Vector256.FusedMultiplyAdd(Vector256.Load(w + 24), v, _d),
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame32 Add(Frame32 o) => new() { _a = _a + o._a, _b = _b + o._b, _c = _c + o._c, _d = _d + o._d };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Frame32 Map<TOp>(TOp op) where TOp : struct, ILaneOp => new()
    {
        _a = op.Apply(_a),
        _b = op.Apply(_b),
        _c = op.Apply(_c),
        _d = op.Apply(_d),
    };
}
