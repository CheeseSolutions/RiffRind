using RiffRind.Dsp.Primitives;

namespace RiffRind.Dsp.Effects;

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
public abstract class Effect : IDisposable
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
    private readonly NativeArena _native = new();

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

    /// <summary>What the current resource was made from (a file path, for the chain builder to compare); null: none. Control thread.</summary>
    public string? ResourceKey { get; private set; }

    /// <summary>
    /// Hands the block a prepared resource (null unloads); the block owns it from here. Control thread.
    /// <paramref name="live"/>: the block may be running on the audio thread, which then swaps it in behind a short
    /// output dip; otherwise it's installed directly. Prepare resources with the effect's own factory (e.g.
    /// <see cref="Amp.Prepare"/>, <see cref="Cab.Prepare"/>).
    /// </summary>
    public void SetResource(IDisposable? resource, string? key, bool live)
    {
        if (resource is not null && ResourceType?.IsInstanceOfType(resource) != true)
            throw new ArgumentException($"{Info.Name} doesn't take a {resource.GetType().Name}.", nameof(resource));
        CollectRetired();
        ResourceKey = key;
        if (!live)
        {
            _resource?.Dispose();
            _resource = resource;
            OnResourceChanged();
            return;
        }
        Interlocked.Exchange(ref _pendingResource, resource ?? NoResource.Instance)?.Dispose(); // an unconsumed one never reached audio
    }

    /// <summary>What <see cref="SetResource"/> accepts (the effect's own prepared type); null: no resources.</summary>
    protected virtual Type? ResourceType => null;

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
    /// Processes in place, with dry/wet handling. <paramref name="right"/> is empty for a mono signal, otherwise as
    /// long as <paramref name="left"/>. <paramref name="dryL"/>/<paramref name="dryR"/> are scratch buffers at least as long.
    /// </summary>
    public void Run(Span<float> left, Span<float> right, Span<float> dryL, Span<float> dryR)
    {
        var frames = left.Length;
        var stereo = !right.IsEmpty;
        if (stereo && right.Length != frames) throw new ArgumentException("The channels differ in length.", nameof(right));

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
            dryL = dryL[..frames];
            left.CopyTo(dryL);
            if (stereo)
            {
                dryR = dryR[..frames];
                right.CopyTo(dryR);
            }
        }

        var step = MaxProcessFrames;
        for (var offset = 0; offset < frames; offset += step)
        {
            var n = Math.Min(step, frames - offset);
            Process(left.Slice(offset, n), stereo ? right.Slice(offset, n) : default);
        }
        SwapResource(left, right);

        if (fading)
        {
            for (var i = 0; i < frames; i++)
            {
                var w = _wet.Next();
                left[i] = dryL[i] + w * (left[i] - dryL[i]);
                if (stereo) right[i] = dryR[i] + w * (right[i] - dryR[i]);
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
    private void SwapResource(Span<float> left, Span<float> right)
    {
        var stereo = !right.IsEmpty;
        var pending = Volatile.Read(ref _pendingResource) is not null;
        if (!pending && _swapGain.Value == 1 && !_swapGain.IsRamping) return;
        _swapGain.SetTarget(pending ? 0 : 1);
        for (var i = 0; i < left.Length; i++)
        {
            var g = _swapGain.Next();
            left[i] *= g;
            if (stereo) right[i] *= g;
        }
        if (!pending || _swapGain.Value != 0) return;
        var next = Interlocked.Exchange(ref _pendingResource, null);
        if (next is null) return;
        var old = _resource;
        _resource = next is NoResource ? null : next;
        if (old is not null)
        {
            for (var i = 0; i < _retired.Length; i++)
                if (Interlocked.CompareExchange(ref _retired[i], old, null) is null) { old = null; break; }
        }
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

    /// <summary>
    /// One sub-block of at most <see cref="MaxProcessFrames"/> frames, in place. <paramref name="right"/> is empty for
    /// a mono signal, otherwise as long as <paramref name="left"/>.
    /// </summary>
    protected abstract void Process(Span<float> left, Span<float> right);

    /// <summary>Zeroed native memory owned by this effect, freed in <see cref="Dispose"/>. Constructor only.</summary>
    private protected NativeBuffer AllocNative(int floats) => _native.Floats(floats);

    public void Dispose()
    {
        _resource?.Dispose();
        _resource = null;
        Interlocked.Exchange(ref _pendingResource, null)?.Dispose();
        CollectRetired();
        _native.Dispose();
        GC.SuppressFinalize(this);
    }

    protected static float DbToGain(float db) => MathF.Pow(10f, db * 0.05f);
}
