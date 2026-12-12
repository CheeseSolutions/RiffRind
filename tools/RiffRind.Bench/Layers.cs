using System.Diagnostics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

/// <summary>
/// rrbench layers [block=128]: one WaveNet layer array (10 layers, kernel 3, dilations 1..512, tanh, 1x1) written
/// four ways: Vector256 (WaveNet's kernel), Vector128 (portable to NEON), TensorPrimitives per operation, and
/// Vector256 with TensorPrimitives.Tanh. Same layout as WaveNet: frame-major, channels padded to 8.
/// </summary>
internal static unsafe class LayersBench
{
    private const int Layers = 10, K = 3;

    private sealed class Net
    {
        public int C, P, Cap, Pos;
        public float*[] Conv = new float*[Layers], Bias = new float*[Layers], Mixin = new float*[Layers],
            W1 = new float*[Layers], B1 = new float*[Layers], Hist = new float*[Layers + 1];
        public float* Head, Cond, Z;
        public int[] Dil = new int[Layers];
    }

    private static float* Alloc(int n)
    {
        var p = (float*)NativeMemory.AlignedAlloc((nuint)(Math.Max(n, 8) * 4), 64);
        new Span<float>(p, Math.Max(n, 8)).Clear();
        return p;
    }

    private static Net Make(int c, int block)
    {
        var rng = new Random(c);
        var p = (c + 7) / 8 * 8;
        var net = new Net { C = c, P = p, Cap = 1024 + block, Pos = 1024 };
        float Rand(double scale) => (float)((rng.NextDouble() - 0.5) * scale);
        void Fill(float* w, int rows, int cols, double scale)
        {
            for (var j = 0; j < cols; j++)
                for (var i = 0; i < c; i++) w[j * p + i] = Rand(scale);
        }
        for (var l = 0; l < Layers; l++)
        {
            net.Dil[l] = 1 << l;
            net.Conv[l] = Alloc(K * c * p); Fill(net.Conv[l], c, K * c, 1.0 / c);
            net.Bias[l] = Alloc(p); Fill(net.Bias[l], c, 1, 0.1);
            net.Mixin[l] = Alloc(p); Fill(net.Mixin[l], c, 1, 1);
            net.W1[l] = Alloc(c * p); Fill(net.W1[l], c, c, 1.0 / c);
            net.B1[l] = Alloc(p); Fill(net.B1[l], c, 1, 0.1);
        }
        for (var l = 0; l <= Layers; l++) net.Hist[l] = Alloc(net.Cap * p);
        net.Head = Alloc(net.Cap * p);
        net.Cond = Alloc(block);
        net.Z = Alloc(32);
        for (var i = 0; i < block; i++) net.Cond[i] = Rand(1);
        // Some history to read from (the input of layer 0 and every layer's lookback).
        for (var l = 0; l <= Layers; l++)
        {
            for (var t = 0; t < net.Cap; t++)
                for (var i = 0; i < c; i++) net.Hist[l][t * p + i] = Rand(1);
        }

        return net;
    }

    private delegate void Kernel(Net net, int layer, int n);

    public static int Run(string[] args)
    {
        var block = args.Length > 1 ? int.Parse(args[1]) : 128;
        (string Name, Kernel Run)[] kernels =
        [
            ("Vector256", Vec256),
            ("Vector128", Vec128),
            ("Tensor", Tensor),
            ("V256+TTanh", Vec256TensorTanh),
        ];
        Console.WriteLine($"µs per {Layers}-layer array over {block} frames (median of 15); max |Δ| against Vector256");
        foreach (var c in new[] { 8, 16, 32 })
        {
            var reference = Output(Make(c, block), kernels[0].Run, block);
            foreach (var (name, kernel) in kernels)
            {
                var net = Make(c, block);
                var delta = Output(Make(c, block), kernel, block).Zip(reference, (a, b) => MathF.Abs(a - b)).Max();
                var times = new List<double>();
                for (var r = 0; r < 20; r++)
                {
                    var sw = Stopwatch.StartNew();
                    for (var rep = 0; rep < 200; rep++)
                        for (var l = 0; l < Layers; l++) kernel(net, l, block);
                    if (r >= 5) times.Add(sw.Elapsed.TotalMicroseconds / 200);
                }
                times.Sort();
                Console.WriteLine($"  {c,2} ch  {name,-11} {times[times.Count / 2],8:F1} µs   Δ {delta:E1}");
            }
        }
        return 0;
    }

    private static float[] Output(Net net, Kernel kernel, int block)
    {
        for (var l = 0; l < Layers; l++) kernel(net, l, block);
        var p = net.P;
        var output = new float[block * p * 2];
        new Span<float>(net.Hist[Layers] + (long)net.Pos * p, block * p).CopyTo(output);
        new Span<float>(net.Head + (long)net.Pos * p, block * p).CopyTo(output.AsSpan(block * p));
        return output;
    }

    // Layer l reads Hist[l] (its input with lookback) and writes Hist[l + 1]; head += z. The head accumulates over
    // repeats in the timing loop, which doesn't change the work.

    private static void Vec256(Net net, int l, int n)
    {
        var p = net.P; var nv = p / 8; var c = net.C; var d = net.Dil[l];
        var hist = net.Hist[l] + (long)net.Pos * p;
        var next = net.Hist[l + 1] + (long)net.Pos * p;
        var z = net.Z;
        for (var t = 0; t < n; t++)
        {
            var acc0 = Vector256.Load(net.Bias[l]);
            var acc1 = nv > 1 ? Vector256.Load(net.Bias[l] + 8) : default;
            var acc2 = nv > 2 ? Vector256.Load(net.Bias[l] + 16) : default;
            var acc3 = nv > 3 ? Vector256.Load(net.Bias[l] + 24) : default;
            for (var tap = 0; tap < K; tap++)
            {
                var x = hist + (long)(t - (K - 1 - tap) * d) * p;
                var wcol = net.Conv[l] + tap * c * p;
                for (var j = 0; j < c; j++, wcol += p)
                {
                    var s = Vector256.Create(x[j]);
                    acc0 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol), s, acc0);
                    if (nv > 1) acc1 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 8), s, acc1);
                    if (nv > 2) acc2 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 16), s, acc2);
                    if (nv > 3) acc3 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 24), s, acc3);
                }
            }
            var cond = Vector256.Create(net.Cond[t]);
            var mix = net.Mixin[l];
            acc0 = Vector256.FusedMultiplyAdd(Vector256.Load(mix), cond, acc0);
            if (nv > 1) acc1 = Vector256.FusedMultiplyAdd(Vector256.Load(mix + 8), cond, acc1);
            if (nv > 2) acc2 = Vector256.FusedMultiplyAdd(Vector256.Load(mix + 16), cond, acc2);
            if (nv > 3) acc3 = Vector256.FusedMultiplyAdd(Vector256.Load(mix + 24), cond, acc3);
            acc0 = Tanh256(acc0); acc1 = Tanh256(acc1); acc2 = Tanh256(acc2); acc3 = Tanh256(acc3);
            var head = net.Head + (long)(net.Pos + t) * p;
            Vector256.Store(acc0, z); (Vector256.Load(head) + acc0).Store(head);
            if (nv > 1) { Vector256.Store(acc1, z + 8); (Vector256.Load(head + 8) + acc1).Store(head + 8); }
            if (nv > 2) { Vector256.Store(acc2, z + 16); (Vector256.Load(head + 16) + acc2).Store(head + 16); }
            if (nv > 3) { Vector256.Store(acc3, z + 24); (Vector256.Load(head + 24) + acc3).Store(head + 24); }

            var xt = hist + (long)t * p;
            var b1 = net.B1[l];
            var o0 = Vector256.Load(xt) + Vector256.Load(b1);
            var o1 = nv > 1 ? Vector256.Load(xt + 8) + Vector256.Load(b1 + 8) : default;
            var o2 = nv > 2 ? Vector256.Load(xt + 16) + Vector256.Load(b1 + 16) : default;
            var o3 = nv > 3 ? Vector256.Load(xt + 24) + Vector256.Load(b1 + 24) : default;
            var w1 = net.W1[l];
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

    private static void Vec128(Net net, int l, int n)
    {
        var p = net.P; var nv = p / 4; var c = net.C; var d = net.Dil[l];
        var hist = net.Hist[l] + (long)net.Pos * p;
        var next = net.Hist[l + 1] + (long)net.Pos * p;
        var z = net.Z;
        var bias = net.Bias[l];
        for (var t = 0; t < n; t++)
        {
            Vector128<float> a0 = Vector128.Load(bias), a1 = Vector128.Load(bias + 4), a2 = default, a3 = default,
                a4 = default, a5 = default, a6 = default, a7 = default;
            if (nv > 2) { a2 = Vector128.Load(bias + 8); a3 = Vector128.Load(bias + 12); }
            if (nv > 4) { a4 = Vector128.Load(bias + 16); a5 = Vector128.Load(bias + 20); a6 = Vector128.Load(bias + 24); a7 = Vector128.Load(bias + 28); }
            for (var tap = 0; tap < K; tap++)
            {
                var x = hist + (long)(t - (K - 1 - tap) * d) * p;
                var w = net.Conv[l] + tap * c * p;
                for (var j = 0; j < c; j++, w += p)
                {
                    var s = Vector128.Create(x[j]);
                    a0 = Vector128.FusedMultiplyAdd(Vector128.Load(w), s, a0);
                    a1 = Vector128.FusedMultiplyAdd(Vector128.Load(w + 4), s, a1);
                    if (nv > 2)
                    {
                        a2 = Vector128.FusedMultiplyAdd(Vector128.Load(w + 8), s, a2);
                        a3 = Vector128.FusedMultiplyAdd(Vector128.Load(w + 12), s, a3);
                    }
                    if (nv > 4)
                    {
                        a4 = Vector128.FusedMultiplyAdd(Vector128.Load(w + 16), s, a4);
                        a5 = Vector128.FusedMultiplyAdd(Vector128.Load(w + 20), s, a5);
                        a6 = Vector128.FusedMultiplyAdd(Vector128.Load(w + 24), s, a6);
                        a7 = Vector128.FusedMultiplyAdd(Vector128.Load(w + 28), s, a7);
                    }
                }
            }
            var cond = Vector128.Create(net.Cond[t]);
            var mix = net.Mixin[l];
            var head = net.Head + (long)(net.Pos + t) * p;
            a0 = Finish(a0, mix, cond, z, head, 0); a1 = Finish(a1, mix, cond, z, head, 4);
            if (nv > 2) { a2 = Finish(a2, mix, cond, z, head, 8); a3 = Finish(a3, mix, cond, z, head, 12); }
            if (nv > 4)
            {
                a4 = Finish(a4, mix, cond, z, head, 16); a5 = Finish(a5, mix, cond, z, head, 20);
                a6 = Finish(a6, mix, cond, z, head, 24); a7 = Finish(a7, mix, cond, z, head, 28);
            }

            var xt = hist + (long)t * p;
            var b1 = net.B1[l];
            Vector128<float> o0 = Vector128.Load(xt) + Vector128.Load(b1), o1 = Vector128.Load(xt + 4) + Vector128.Load(b1 + 4),
                o2 = default, o3 = default, o4 = default, o5 = default, o6 = default, o7 = default;
            if (nv > 2) { o2 = Vector128.Load(xt + 8) + Vector128.Load(b1 + 8); o3 = Vector128.Load(xt + 12) + Vector128.Load(b1 + 12); }
            if (nv > 4)
            {
                o4 = Vector128.Load(xt + 16) + Vector128.Load(b1 + 16); o5 = Vector128.Load(xt + 20) + Vector128.Load(b1 + 20);
                o6 = Vector128.Load(xt + 24) + Vector128.Load(b1 + 24); o7 = Vector128.Load(xt + 28) + Vector128.Load(b1 + 28);
            }
            var w1 = net.W1[l];
            for (var j = 0; j < c; j++, w1 += p)
            {
                var s = Vector128.Create(z[j]);
                o0 = Vector128.FusedMultiplyAdd(Vector128.Load(w1), s, o0);
                o1 = Vector128.FusedMultiplyAdd(Vector128.Load(w1 + 4), s, o1);
                if (nv > 2)
                {
                    o2 = Vector128.FusedMultiplyAdd(Vector128.Load(w1 + 8), s, o2);
                    o3 = Vector128.FusedMultiplyAdd(Vector128.Load(w1 + 12), s, o3);
                }
                if (nv > 4)
                {
                    o4 = Vector128.FusedMultiplyAdd(Vector128.Load(w1 + 16), s, o4);
                    o5 = Vector128.FusedMultiplyAdd(Vector128.Load(w1 + 20), s, o5);
                    o6 = Vector128.FusedMultiplyAdd(Vector128.Load(w1 + 24), s, o6);
                    o7 = Vector128.FusedMultiplyAdd(Vector128.Load(w1 + 28), s, o7);
                }
            }
            var dst = next + (long)t * p;
            o0.Store(dst); o1.Store(dst + 4);
            if (nv > 2) { o2.Store(dst + 8); o3.Store(dst + 12); }
            if (nv > 4) { o4.Store(dst + 16); o5.Store(dst + 20); o6.Store(dst + 24); o7.Store(dst + 28); }

        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Finish(Vector128<float> a, float* mix, Vector128<float> cond, float* z, float* head, int at)
    {
        a = Tanh128(Vector128.FusedMultiplyAdd(Vector128.Load(mix + at), cond, a));
        a.Store(z + at);
        (Vector128.Load(head + at) + a).Store(head + at);
        return a;
    }

    private static void Tensor(Net net, int l, int n)
    {
        var p = net.P; var c = net.C; var d = net.Dil[l];
        var hist = net.Hist[l] + (long)net.Pos * p;
        var next = net.Hist[l + 1] + (long)net.Pos * p;
        var z = new Span<float>(net.Z, p);
        var bias = new ReadOnlySpan<float>(net.Bias[l], p);
        var mix = new ReadOnlySpan<float>(net.Mixin[l], p);
        var b1 = new ReadOnlySpan<float>(net.B1[l], p);
        for (var t = 0; t < n; t++)
        {
            bias.CopyTo(z);
            for (var tap = 0; tap < K; tap++)
            {
                var x = hist + (long)(t - (K - 1 - tap) * d) * p;
                var w = net.Conv[l] + tap * c * p;
                for (var j = 0; j < c; j++, w += p) TensorPrimitives.MultiplyAdd(new ReadOnlySpan<float>(w, p), x[j], z, z);
            }
            TensorPrimitives.MultiplyAdd(mix, net.Cond[t], z, z);
            TensorPrimitives.Tanh(z, z);
            var head = new Span<float>(net.Head + (long)(net.Pos + t) * p, p);
            TensorPrimitives.Add(head, z, head);
            var dst = new Span<float>(next + (long)t * p, p);
            TensorPrimitives.Add(new ReadOnlySpan<float>(hist + (long)t * p, p), b1, dst);
            var w1 = net.W1[l];
            for (var j = 0; j < c; j++, w1 += p) TensorPrimitives.MultiplyAdd(new ReadOnlySpan<float>(w1, p), z[j], dst, dst);
        }
    }

    /// <summary>Vector256 for the products, TensorPrimitives.Tanh (exact, exp-based) for the activation.</summary>
    private static void Vec256TensorTanh(Net net, int l, int n)
    {
        var p = net.P; var nv = p / 8; var c = net.C; var d = net.Dil[l];
        var hist = net.Hist[l] + (long)net.Pos * p;
        var next = net.Hist[l + 1] + (long)net.Pos * p;
        var z = net.Z;
        var zs = new Span<float>(z, p);
        for (var t = 0; t < n; t++)
        {
            var acc0 = Vector256.Load(net.Bias[l]);
            var acc1 = nv > 1 ? Vector256.Load(net.Bias[l] + 8) : default;
            var acc2 = nv > 2 ? Vector256.Load(net.Bias[l] + 16) : default;
            var acc3 = nv > 3 ? Vector256.Load(net.Bias[l] + 24) : default;
            for (var tap = 0; tap < K; tap++)
            {
                var x = hist + (long)(t - (K - 1 - tap) * d) * p;
                var wcol = net.Conv[l] + tap * c * p;
                for (var j = 0; j < c; j++, wcol += p)
                {
                    var s = Vector256.Create(x[j]);
                    acc0 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol), s, acc0);
                    if (nv > 1) acc1 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 8), s, acc1);
                    if (nv > 2) acc2 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 16), s, acc2);
                    if (nv > 3) acc3 = Vector256.FusedMultiplyAdd(Vector256.Load(wcol + 24), s, acc3);
                }
            }
            var cond = Vector256.Create(net.Cond[t]);
            var mix = net.Mixin[l];
            Vector256.FusedMultiplyAdd(Vector256.Load(mix), cond, acc0).Store(z);
            if (nv > 1) Vector256.FusedMultiplyAdd(Vector256.Load(mix + 8), cond, acc1).Store(z + 8);
            if (nv > 2) Vector256.FusedMultiplyAdd(Vector256.Load(mix + 16), cond, acc2).Store(z + 16);
            if (nv > 3) Vector256.FusedMultiplyAdd(Vector256.Load(mix + 24), cond, acc3).Store(z + 24);
            TensorPrimitives.Tanh(zs, zs);
            var head = net.Head + (long)(net.Pos + t) * p;
            for (var v = 0; v < nv; v++) (Vector256.Load(head + 8 * v) + Vector256.Load(z + 8 * v)).Store(head + 8 * v);

            var xt = hist + (long)t * p;
            var b1 = net.B1[l];
            var o0 = Vector256.Load(xt) + Vector256.Load(b1);
            var o1 = nv > 1 ? Vector256.Load(xt + 8) + Vector256.Load(b1 + 8) : default;
            var o2 = nv > 2 ? Vector256.Load(xt + 16) + Vector256.Load(b1 + 16) : default;
            var o3 = nv > 3 ? Vector256.Load(xt + 24) + Vector256.Load(b1 + 24) : default;
            var w1 = net.W1[l];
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

    private static Vector256<float> Tanh256(Vector256<float> a)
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

    private static Vector128<float> Tanh128(Vector128<float> a)
    {
        var x = Vector128.Clamp(a, Vector128.Create(-8.01773357391357422f), Vector128.Create(8.01773357391357422f));
        var x2 = x * x;
        var p = Vector128.FusedMultiplyAdd(Vector128.Create(1.394553628e-8f), x2, Vector128.Create(2.102733560e-5f));
        p = Vector128.FusedMultiplyAdd(p, x2, Vector128.Create(3.520756727e-3f));
        p = Vector128.FusedMultiplyAdd(p, x2, Vector128.Create(1.340216100e-1f));
        var q = Vector128.FusedMultiplyAdd(Vector128.Create(8.015776984e-7f), x2, Vector128.Create(3.326951409e-4f));
        q = Vector128.FusedMultiplyAdd(q, x2, Vector128.Create(2.597254514e-2f));
        q = Vector128.FusedMultiplyAdd(q, x2, Vector128.Create(4.673548340e-1f));
        q = Vector128.FusedMultiplyAdd(q, x2, Vector128.Create(1f));
        p = Vector128.FusedMultiplyAdd(x2 * x, p, x);
        return p / q;
    }
}
