using System.Runtime.CompilerServices;

namespace RiffRind.Dsp.Primitives;

/// <summary>
/// Filters in series with a state per channel (a cabinet, an acoustic body, a graphic EQ): the effect sets
/// <see cref="Filters"/> (and switches off the ones that do nothing), then runs each sample through.
/// </summary>
internal sealed class FilterBank(int count, int channels = 2)
{
    public readonly Svf[] Filters = new Svf[count];
    /// <summary>Filters left out (a flat band).</summary>
    public readonly bool[] Off = new bool[count];
    private readonly Svf.State[] _state = new Svf.State[channels * count];

    public int Count => Filters.Length;

    public void Reset() => Array.Clear(_state);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Process(int channel, float v)
    {
        var s = channel * Filters.Length;
        for (var f = 0; f < Filters.Length; f++)
            if (!Off[f]) v = Filters[f].Process(ref _state[s + f], v);
        return v;
    }
}
