using System.Runtime.CompilerServices;

namespace Fretbuzz.Dsp.Primitives;

/// <summary>
/// A circular delay line in native memory with fractional (cubic) reads. The buffer is allocated for the largest
/// sample rate; <see cref="Configure"/> picks the power-of-two length the current rate needs, so clearing it on the
/// audio thread stays cheap.
/// </summary>
public unsafe struct DelayLine
{
    private float* _buffer;
    private int _capacity, _mask, _write;

    public static int SizeFor(int maxDelaySamples) => (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)(maxDelaySamples + 4));

    public void Init(float* buffer, int capacity)
    {
        _buffer = buffer;
        _capacity = capacity;
        _mask = capacity - 1;
        _write = 0;
    }

    /// <summary>Uses only as much of the buffer as <paramref name="maxDelaySamples"/> needs, and clears it.</summary>
    public void Configure(int maxDelaySamples)
    {
        _mask = Math.Min(SizeFor(maxDelaySamples), _capacity) - 1;
        _write = 0;
        Clear();
    }

    public readonly int MaxDelay => _mask - 3;

    public readonly void Clear() => new Span<float>(_buffer, _mask + 1).Clear();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(float x)
    {
        _buffer[_write] = x;
        _write = (_write + 1) & _mask;
    }

    /// <summary>The sample written <paramref name="delay"/> samples ago (integer, ≥ 1).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float ReadInt(int delay) => _buffer[(_write - delay) & _mask];

    /// <summary>Fractional delay (≥ 1) with 4-point Hermite interpolation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float Read(float delay)
    {
        delay = Math.Clamp(delay, 1f, MaxDelay);
        var d = (int)delay;
        var f = delay - d;
        var i = _write - d;
        var xm1 = _buffer[(i + 1) & _mask];
        var x0 = _buffer[i & _mask];
        var x1 = _buffer[(i - 1) & _mask];
        var x2 = _buffer[(i - 2) & _mask];
        var c1 = 0.5f * (x1 - xm1);
        var c2 = xm1 - 2.5f * x0 + 2f * x1 - 0.5f * x2;
        var c3 = 0.5f * (x2 - xm1) + 1.5f * (x0 - x1);
        return ((c3 * f + c2) * f + c1) * f + x0;
    }
}
