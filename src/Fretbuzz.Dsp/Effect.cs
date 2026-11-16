using System.Runtime.InteropServices;

namespace Fretbuzz.Dsp;

/// <summary>
/// A built-in effect. Parameters are set from control threads (<see cref="SetParam"/>, lock-free) and smoothed on
/// the audio thread. The base class handles the click-free parts every effect needs: enable/bypass crossfades,
/// and switching discrete parameters behind a short dip to dry.
/// </summary>
/// <remarks>
/// Lifetime: created and disposed on a control thread; buffers that scale with the sample rate are allocated for
/// <see cref="MaxSampleRate"/> up front (native memory, see <see cref="AllocNative"/>), so a rate change needs no
/// allocation. Everything called from <see cref="Run"/> must be allocation-, lock- and I/O-free.
/// </remarks>
public abstract unsafe class Effect : IDisposable
{
    public const int MaxSampleRate = 192000;
    public const int SubBlock = 32;                    // coefficient update granularity
    private const float FadeMs = 10;

    private readonly float[] _targets;                 // written by control threads
    private readonly int[] _discrete;                  // active discrete values (audio thread)
    private readonly Smoother[] _params;
    private int _enabled = 1;
    private Smoother _wet;                             // 0 = dry, 1 = fully processed
    private bool _pendingDiscrete;
    private readonly List<nint> _native = [];

    protected Effect(EffectInfo info)
    {
        Info = info;
        var ps = info.Params;
        _targets = new float[ps.Length];
        _discrete = new int[ps.Length];
        _params = new Smoother[ps.Length];
        for (var i = 0; i < ps.Length; i++)
        {
            _targets[i] = ps[i].Default;
            _discrete[i] = (int)ps[i].Default;
            _params[i].Snap(ps[i].Default);
        }
        _wet.Snap(1);
    }

    public EffectInfo Info { get; }
    public float SampleRate { get; private set; }

    // ---------------- control thread ----------------

    public void SetParam(int index, float value)
    {
        if ((uint)index < (uint)_targets.Length) Volatile.Write(ref _targets[index], Info.Params[index].Clamp(value));
    }

    public float GetParam(int index) => (uint)index < (uint)_targets.Length ? Volatile.Read(ref _targets[index]) : float.NaN;

    public bool Enabled
    {
        get => Volatile.Read(ref _enabled) != 0;
        set => Volatile.Write(ref _enabled, value ? 1 : 0);
    }

    /// <summary>Sets parameters to their targets at once, without ramps (a freshly built block). Control thread, before publishing.</summary>
    public void SnapParams()
    {
        for (var i = 0; i < _targets.Length; i++)
        {
            _params[i].Snap(_targets[i]);
            _discrete[i] = (int)_targets[i];
        }
        _wet.Snap(Enabled ? 1 : 0);
    }

    // ---------------- audio thread ----------------

    /// <summary>Applies a sample rate: smoother ramps and <see cref="OnSampleRate"/>. No allocation.</summary>
    public void SetSampleRate(float rate)
    {
        SampleRate = rate;
        var ps = Info.Params;
        for (var i = 0; i < ps.Length; i++) _params[i].Configure(rate, ps[i].SmoothingMs);
        _wet.Configure(rate, FadeMs);
        OnSampleRate();
        Reset();
    }

    /// <summary>
    /// Processes in place, with dry/wet handling. <paramref name="right"/> is null for a mono signal.
    /// <paramref name="dryL"/>/<paramref name="dryR"/> are scratch buffers of at least <paramref name="frames"/>.
    /// </summary>
    public void Run(float* left, float* right, int frames, float* dryL, float* dryR)
    {
        // Pick up parameter targets once per block.
        var ps = Info.Params;
        for (var i = 0; i < ps.Length; i++)
        {
            var target = Volatile.Read(ref _targets[i]);
            if (!ps[i].IsDiscrete) _params[i].SetTarget(target);
            else if ((int)target != _discrete[i]) _pendingDiscrete = true;
        }

        var on = Volatile.Read(ref _enabled) != 0;
        if (_wet.Value == 0 && !_wet.IsRamping)
        {
            // Fully dry. Discrete switches apply here; bypassed blocks cost nothing; a block being
            // (re)enabled starts from a clean state, one coming back from a switch dip keeps its state.
            if (_pendingDiscrete) ApplyDiscrete();
            if (!on) return;
            if (!_resumeAfterDip) Reset();
            _resumeAfterDip = false;
        }
        _wet.SetTarget(on && !_pendingDiscrete ? 1f : 0f);

        var fading = _wet.IsRamping || _wet.Value < 1;
        if (fading)
        {
            Buffer.MemoryCopy(left, dryL, frames * sizeof(float), frames * sizeof(float));
            if (right != null) Buffer.MemoryCopy(right, dryR, frames * sizeof(float), frames * sizeof(float));
        }

        for (var offset = 0; offset < frames; offset += SubBlock)
        {
            var n = Math.Min(SubBlock, frames - offset);
            Process(left + offset, right == null ? null : right + offset, n);
        }

        if (fading)
        {
            for (var i = 0; i < frames; i++)
            {
                var w = _wet.Next();
                left[i] = dryL[i] + w * (left[i] - dryL[i]);
                if (right != null) right[i] = dryR[i] + w * (right[i] - dryR[i]);
            }
            if (_wet.Value == 0 && !_wet.IsRamping && _pendingDiscrete && on)
            {
                ApplyDiscrete();
                _resumeAfterDip = true; // a switch, not a re-enable: keep the state
            }
        }
    }

    private bool _resumeAfterDip;

    private void ApplyDiscrete()
    {
        var ps = Info.Params;
        for (var i = 0; i < ps.Length; i++)
            if (ps[i].IsDiscrete) _discrete[i] = (int)Volatile.Read(ref _targets[i]);
        _pendingDiscrete = false;
        OnDiscreteChanged();
    }

    /// <summary>Smoothed value of a continuous parameter.</summary>
    protected ref Smoother P(int index) => ref _params[index];

    /// <summary>Active value of a discrete parameter.</summary>
    protected int D(int index) => _discrete[index];

    /// <summary>Recomputes rate-dependent constants. Audio thread; no allocation.</summary>
    protected virtual void OnSampleRate() { }

    /// <summary>A discrete parameter switched (while the effect is faded to dry).</summary>
    protected virtual void OnDiscreteChanged() { }

    /// <summary>Clears all signal state (delay lines, filters, envelopes). Audio thread; no allocation.</summary>
    public abstract void Reset();

    /// <summary>One sub-block of at most <see cref="SubBlock"/> frames, in place. <paramref name="right"/> null = mono.</summary>
    protected abstract void Process(float* left, float* right, int frames);

    /// <summary>Zeroed native memory owned by this effect, freed in <see cref="Dispose"/>. Constructor only.</summary>
    protected float* AllocNative(int floats)
    {
        var p = NativeMemory.AlignedAlloc((nuint)(floats * sizeof(float)), 64);
        NativeMemory.Clear(p, (nuint)(floats * sizeof(float)));
        _native.Add((nint)p);
        return (float*)p;
    }

    public void Dispose()
    {
        foreach (var p in _native) NativeMemory.AlignedFree((void*)p);
        _native.Clear();
        GC.SuppressFinalize(this);
    }

    protected static float DbToGain(float db) => MathF.Pow(10f, db * 0.05f);
}
