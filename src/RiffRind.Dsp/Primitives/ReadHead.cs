using System.Runtime.CompilerServices;

namespace RiffRind.Dsp.Primitives;

/// <summary>
/// Where a delay reads (in samples), reaching a new time by crossfading to a second head over a fixed time: no
/// click and no pitch sweep (<see cref="Effects.Delay"/>, <see cref="Effects.TapeEcho"/>).
/// </summary>
internal struct ReadHead
{
    private float _head, _next, _fade; // _fade > 0 while crossfading to _next

    public ReadHead() => Reset();

    public void Reset()
    {
        _head = -1;
        _fade = 0;
    }

    /// <summary>The fade's step per sample for a crossfade of <paramref name="ms"/> at <paramref name="msToSamples"/>.</summary>
    public static float Step(float ms, float msToSamples) => 1 / (ms * msToSamples);

    /// <summary>Asks for <paramref name="target"/> samples: the first time it is taken at once, later it fades in (one fade at a time).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Seek(float target, float step)
    {
        if (_head < 0) _head = target;
        if (_fade == 0 && MathF.Abs(target - _head) > 0.5f) { _next = target; _fade = step; }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float Read(in DelayLine line, float mod) =>
        _fade > 0
            ? (1 - _fade) * line.Read(_head + mod) + _fade * line.Read(_next + mod)
            : line.Read(_head + mod);

    /// <summary>After each sample: the fade goes on.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Advance(float step)
    {
        if (_fade == 0) return;
        _fade += step;
        if (_fade < 1) return;
        _head = _next;
        _fade = 0;
    }
}
