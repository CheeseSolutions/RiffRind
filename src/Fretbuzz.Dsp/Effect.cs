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

    // Resources (amp models, IRs): built on a control thread, handed to the audio thread, retired back.
    private IDisposable? _resource;                    // audio thread's current one
    private IDisposable? _pendingResource;             // control → audio
    private readonly IDisposable?[] _retired = new IDisposable?[4]; // audio → control (disposed there)
    private Smoother _swapGain;                        // output dip while swapping a resource
    private const float SwapFadeMs = 5;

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
        _swapGain.Snap(1);
    }

    public EffectInfo Info { get; }

    /// <summary>Whether this instance can stay in a rebuilt chain for <paramref name="spec"/> (same id assumed).</summary>
    public virtual bool CanReuseFor(BlockSpec spec) => Info.Type == spec.Type;

    /// <summary>The file this block was loaded from (null: none). Control thread.</summary>
    public string? ResourcePath { get; private set; }

    /// <summary>
    /// Loads <paramref name="path"/> (null unloads) and hands it to the block. Control thread; may take a while.
    /// <paramref name="live"/>: the block may be running on the audio thread, which then swaps it in behind a short
    /// output dip; otherwise it's installed directly. Returns null or an error (the previous resource is kept).
    /// </summary>
    public string? LoadResource(string? path, float sampleRate, bool live)
    {
        CollectRetired();
        IDisposable? created = null;
        if (path is not null)
        {
            try { created = CreateResource(path, sampleRate > 0 ? sampleRate : 48000); }
            catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                return $"{Path.GetFileName(path)}: {e.Message}";
            }
        }
        ResourcePath = path;
        if (!live)
        {
            _resource?.Dispose();
            _resource = created;
            OnResourceChanged();
            return null;
        }
        Interlocked.Exchange(ref _pendingResource, created ?? NoResource.Instance)?.Dispose(); // an unconsumed one never reached audio
        return null;
    }

    /// <summary>Builds the object behind a resource file. Control thread. Override in blocks with a <see cref="ResourceKind"/>.</summary>
    protected virtual IDisposable CreateResource(string path, float sampleRate) =>
        throw new NotSupportedException($"{Info.Name} doesn't take a file.");

    /// <summary>The current resource (audio thread), or null.</summary>
    protected T? Resource<T>() where T : class, IDisposable => _resource as T;

    /// <summary>The resource changed (audio thread, or control thread before publishing).</summary>
    protected virtual void OnResourceChanged() { }

    private void CollectRetired()
    {
        for (var i = 0; i < _retired.Length; i++) Interlocked.Exchange(ref _retired[i], null)?.Dispose();
    }

    /// <summary>Marks "unload" in the pending slot (null there means nothing pending).</summary>
    private sealed class NoResource : IDisposable
    {
        public static readonly NoResource Instance = new();
        public void Dispose() { }
    }

    /// <summary>Frames per <see cref="Process"/> call; blocks that need the host block whole override it.</summary>
    protected virtual int MaxProcessFrames => SubBlock;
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
        _swapGain.Configure(rate, SwapFadeMs);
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

        var step = MaxProcessFrames;
        for (var offset = 0; offset < frames; offset += step)
        {
            var n = Math.Min(step, frames - offset);
            Process(left + offset, right == null ? null : right + offset, n);
        }
        SwapResource(left, right, frames);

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

    /// <summary>A pending resource: dip the output to silence, swap at the bottom, come back.</summary>
    private void SwapResource(float* left, float* right, int frames)
    {
        var pending = Volatile.Read(ref _pendingResource) is not null;
        if (!pending && _swapGain.Value == 1 && !_swapGain.IsRamping) return;
        _swapGain.SetTarget(pending ? 0 : 1);
        for (var i = 0; i < frames; i++)
        {
            var g = _swapGain.Next();
            left[i] *= g;
            if (right != null) right[i] *= g;
        }
        if (!pending || _swapGain.Value != 0) return;
        var next = Interlocked.Exchange(ref _pendingResource, null);
        if (next is null) return;
        var old = _resource;
        _resource = next is NoResource ? null : next;
        if (old is not null)
            for (var i = 0; i < _retired.Length; i++)
                if (Interlocked.CompareExchange(ref _retired[i], old, null) is null) { old = null; break; }
        // (If all retired slots are full, the old resource is leaked rather than freed on the audio thread.)
        OnResourceChanged();
        Reset();
    }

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
        _resource?.Dispose();
        _resource = null;
        Interlocked.Exchange(ref _pendingResource, null)?.Dispose();
        CollectRetired();
        foreach (var p in _native) NativeMemory.AlignedFree((void*)p);
        _native.Clear();
        GC.SuppressFinalize(this);
    }

    protected static float DbToGain(float db) => MathF.Pow(10f, db * 0.05f);
}
