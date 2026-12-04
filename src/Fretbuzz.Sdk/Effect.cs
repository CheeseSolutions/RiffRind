
namespace Fretbuzz.Sdk;

/// <summary>
/// An effect plugin. Fretbuzz finds every public, non-abstract subclass with a public parameterless constructor in a
/// plugin assembly.
/// </summary>
/// <remarks>
/// <para><b>Threads.</b> The constructor, <see cref="Info"/>, <see cref="OnPrepare"/> and <see cref="Dispose"/> run on a
/// control thread. <see cref="Process"/>, <see cref="Reset"/> and <see cref="OnParamChanged"/> run on the processing
/// thread (the audio thread itself in inline mode), one at a time: they must not allocate, lock, log, do I/O or
/// throw. Allocate everything in the constructor or <see cref="OnPrepare"/>. The Fretbuzz.Sdk analyzer (FB0001)
/// flags allocations in these methods, and the host measures them at runtime.</para>
/// <para><b>Hot reload.</b> When the plugin assembly changes, Fretbuzz loads the new version, creates new instances,
/// gives them the current parameter values and swaps them in. Internal state (delay lines…) starts fresh.</para>
/// </remarks>
public abstract class Effect : IDisposable
{
    private float[]? _values;
    private EffectInfo? _info;   // asked for once: the processing thread never calls the author's getter

    /// <summary>The effect's id, name and parameters. Must return the same description every time.</summary>
    public abstract EffectInfo Info { get; }

    /// <summary>The sample rate, valid from <see cref="OnPrepare"/> on.</summary>
    protected float SampleRate { get; private set; }

    /// <summary>The largest block <see cref="Process"/> will get.</summary>
    protected int MaxFrames { get; private set; }

    /// <summary>The current value of parameter <paramref name="index"/> (in <see cref="Info"/>'s order).</summary>
    protected float Param(int index) => Values[index];

    private float[] Values => _values ??= [.. (_info ??= Info).Params.Select(p => p.Default)];

    /// <summary>Host: sets the rate and block size, then calls <see cref="OnPrepare"/>. Control thread.</summary>
    public void Prepare(float sampleRate, int maxFrames)
    {
        SampleRate = sampleRate;
        MaxFrames = maxFrames;
        _ = Values;
        OnPrepare();
    }

    /// <summary>Allocate buffers and compute rate-dependent constants here. Control thread.</summary>
    protected virtual void OnPrepare() { }

    /// <summary>Host: applies a parameter value and calls <see cref="OnParamChanged"/>. Processing thread.</summary>
    public void SetParam(int index, float value)
    {
        var values = Values;
        if ((uint)index >= (uint)values.Length) return;
        var clamped = _info!.Params[index].Clamp(value);
        if (values[index] == clamped) return;
        values[index] = clamped;
        OnParamChanged(index, clamped);
    }

    /// <summary>A parameter changed (before the next <see cref="Process"/>). Processing thread.</summary>
    protected virtual void OnParamChanged(int index, float value) { }

    /// <summary>Clears the signal state (delay lines, filters, envelopes). Processing thread.</summary>
    public virtual void Reset() { }

    /// <summary>
    /// Processes one block in place. <paramref name="right"/> is empty while the signal is mono, unless
    /// <see cref="EffectInfo.MakesStereo"/> is set: then both channels are always there (the right one starts as a
    /// copy of the left). Processing thread.
    /// </summary>
    public abstract void Process(Span<float> left, Span<float> right);

    /// <summary>Releases what the constructor or <see cref="OnPrepare"/> acquired. Control thread.</summary>
    public virtual void Dispose() => GC.SuppressFinalize(this);
}
