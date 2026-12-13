using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RiffRind.Audio.PluginFormats;

public enum PluginFormat { Clap, Vst3 }

/// <summary>A parameter as the host shows it. Values are plain (CLAP) or normalized 0..1 (VST3).</summary>
/// <remarks><see cref="Steps"/> &gt; 0: the value takes <c>Steps + 1</c> evenly spaced values from Min to Max (a list).</remarks>
public sealed record NativeParam(uint Id, string Name, string Module, double Min, double Max, double Default,
    bool Stepped, bool Hidden, bool ReadOnly, bool Bypass, int Steps = 0, string Unit = "");

/// <summary>
/// A native (CLAP/VST3) plugin instance hosted in the engine (ADR 0008). Its "main thread" is the control thread
/// that calls the engine API (the app's UI thread); <see cref="Process"/> runs on the audio thread.
/// </summary>
/// <remarks>
/// The audio thread never waits: it takes the instance with a try-lock (<see cref="_owner"/>) and passes the signal
/// through for that block if the control thread holds it (only for deactivation, parameter flushes while not
/// processing, and teardown, never while audio is expected).
/// </remarks>
public abstract unsafe class NativePlugin : IDisposable
{
    public const int MaxFrames = 4096;
    private const int QueueSize = 1024;

    private int _owner;                         // 0 free, 1 audio, 2 control
    private readonly ParamChange* _queue;       // control → audio parameter changes (SPSC)
    private long _queueWrite, _queueRead;
    private int _wantStop, _wantReset;
    private long _lastProcess;                  // Stopwatch timestamp of the last processed block
    private int _stateGen, _paramsGen;
    protected bool Started { get; set; }                     // processing started (audio thread, or control while owning)
    private volatile bool _disposed;

    protected NativePlugin(PluginFormat format, string path, string pluginId)
    {
        Format = format;
        Path = path;
        PluginId = pluginId;
        _queue = (ParamChange*)NativeMemory.AllocZeroed(QueueSize, (nuint)sizeof(ParamChange));
        OutL = (float*)NativeMemory.AllocZeroed(MaxFrames, sizeof(float));
        OutR = (float*)NativeMemory.AllocZeroed(MaxFrames, sizeof(float));
        Mono = (float*)NativeMemory.AllocZeroed(MaxFrames, sizeof(float));
    }

    public PluginFormat Format { get; }
    public string Path { get; }
    public string PluginId { get; }
    public string Name { get; protected set; } = "";
    public string Vendor { get; protected set; } = "";
    public NativeParam[] Params { get; protected set; } = [];
    /// <summary>Current values by parameter index (written by both threads, read by the UI).</summary>
    protected double[] Values { get; set; } = [];
    protected Dictionary<uint, int> IndexById { get; set; } = [];
    public int InChannels { get; protected set; } = 2;
    public int OutChannels { get; protected set; } = 2;
    public int Latency { get; protected set; }
    public bool Active { get; protected set; }
    public double SampleRate { get; protected set; }
    /// <summary>Why the plugin stopped (it reported an error), or null.</summary>
    public string? Fault => Volatile.Read(ref _failed) == 0 ? null
        : _failedStatus == 0 ? $"{Name} reported a processing error" : $"{Name} reported a processing error ({_failedStatus})";
    private int _failed, _failedStatus;
    protected bool Failed => Volatile.Read(ref _failed) != 0;

    /// <summary>Audio thread: the plugin's processing call failed (with the format's status, 0 when it has none).
    /// The words are made when <see cref="Fault"/> is asked for, never here.</summary>
    protected void FailProcessing(int status = 0)
    {
        _failedStatus = status;
        Volatile.Write(ref _failed, 1);
    }
    public abstract bool HasGui { get; }
    public bool GuiOpen { get; protected set; }
    /// <summary>Increments when the plugin's state changed (parameters, its own edits): time to save it.</summary>
    public int StateGen => Volatile.Read(ref _stateGen);
    /// <summary>Increments when the parameter list changed.</summary>
    public int ParamsGen => Volatile.Read(ref _paramsGen);
    public bool IsDisposed => _disposed;

    protected float* OutL { get; }
    protected float* OutR { get; }
    protected float* Mono { get; }

    protected void MarkDirty() => Interlocked.Increment(ref _stateGen);
    protected void MarkParamsChanged() => Interlocked.Increment(ref _paramsGen);

    // ---------------- control thread ----------------

    public double GetParam(int index)
    {
        var values = Values;
        return (uint)index < (uint)values.Length ? Volatile.Read(ref values[index]) : double.NaN;
    }

    public void SetParam(int index, double value)
    {
        var ps = Params;
        if ((uint)index >= (uint)ps.Length || ps[index].ReadOnly) return;
        var q = ps[index];
        value = Math.Clamp(value, q.Min, q.Max);
        if (q.Stepped) value = Math.Round(value);
        else if (q.Steps > 0 && q.Max > q.Min) value = q.Min + Math.Round((value - q.Min) / (q.Max - q.Min) * q.Steps) / q.Steps * (q.Max - q.Min);
        Volatile.Write(ref Values[index], value);
        OnControlParam(index, value);
        Enqueue(q.Id, value);
    }

    /// <summary>
    /// The plugin's editor changed a parameter on the main thread (VST3 performEdit): record it and pass it to the
    /// audio side.
    /// </summary>
    protected void EditFromPlugin(uint id, double value)
    {
        if (!IndexById.TryGetValue(id, out var index)) return;
        var values = Values;
        if ((uint)index < (uint)values.Length) Volatile.Write(ref values[index], value);
        Enqueue(id, value);
    }

    /// <summary>Main thread (the queue's only producer).</summary>
    private void Enqueue(uint id, double value)
    {
        var w = _queueWrite;
        if (w - Volatile.Read(ref _queueRead) >= QueueSize) return; // full: the audio thread is far behind
        _queue[w % QueueSize] = new ParamChange(id, value);
        Volatile.Write(ref _queueWrite, w + 1);
        MarkDirty();
    }

    /// <summary>A parameter changed from the host (VST3: tell the controller too).</summary>
    protected virtual void OnControlParam(int index, double value) { }

    public abstract string ParamText(int index, double value);

    /// <summary>Prepares for processing at this rate (restarts an active plugin). Null or an error.</summary>
    public string? Activate(double sampleRate)
    {
        if (Active && sampleRate == SampleRate) return null;
        Deactivate();
        var error = DoActivate(sampleRate, MaxFrames);
        if (error is null) { Active = true; SampleRate = sampleRate; Volatile.Write(ref _failed, 0); }
        return error;
    }

    public void Deactivate()
    {
        if (!Active) return;
        // Let the audio thread stop processing itself if it's running; otherwise do it here.
        Volatile.Write(ref _wantStop, 1);
        var deadline = Environment.TickCount64 + 60;
        while (Volatile.Read(ref _wantStop) != 0 && Environment.TickCount64 < deadline) Thread.Sleep(1);
        Exclusive(() =>
        {
            if (Started) AsAudioThread(DoStopProcessing);
            Started = false;
            Volatile.Write(ref _wantStop, 0);
            Active = false;
            DoDeactivate();
        });
    }

    /// <summary>Runs <paramref name="action"/> while the audio thread can't touch the plugin.</summary>
    protected void Exclusive(Action action)
    {
        while (Interlocked.CompareExchange(ref _owner, 2, 0) != 0) Thread.Sleep(0);
        try { action(); }
        finally { Volatile.Write(ref _owner, 0); }
    }

    protected static void AsAudioThread(Action action)
    {
        NativePlugins.AudioThread = true;
        try { action(); }
        finally { NativePlugins.AudioThread = false; }
    }

    /// <summary>Control thread, regularly: main-thread callbacks, parameter flushes while audio isn't running.</summary>
    public virtual void Idle()
    {
        if (_disposed) return;
        var idle = Stopwatch.GetElapsedTime(Volatile.Read(ref _lastProcess)) > TimeSpan.FromMilliseconds(100);
        if (idle && (Volatile.Read(ref _queueWrite) != Volatile.Read(ref _queueRead) || FlushRequested))
        {
            FlushRequested = false;
            Exclusive(() =>
            {
                if (Started) return; // the audio thread stopped mid-processing; the next block applies them
                var n = TakeChanges(out var first);
                DoFlush(first, n);
            });
        }
    }

    protected bool FlushRequested { get; set; }

    public abstract byte[]? SaveState(out string? error);
    public abstract string? LoadState(byte[] state);
    public virtual string? OpenGui() => "this plugin has no editor";
    public virtual void CloseGui() { }

    // ---------------- audio thread ----------------

    /// <summary>
    /// One block in place. <paramref name="right"/> is empty for a mono signal, otherwise as long as
    /// <paramref name="left"/>; when <see cref="OutChannels"/> is 2 the block makes the signal stereo, so it is never
    /// empty then. Blocks longer than <see cref="MaxFrames"/> pass through after the first <see cref="MaxFrames"/>.
    /// </summary>
    public void Process(Span<float> left, Span<float> right)
    {
        if (Interlocked.CompareExchange(ref _owner, 1, 0) != 0) return; // the control thread has it: pass through
        NativePlugins.AudioThread = true;
        try
        {
            if (_disposed || !Active || Volatile.Read(ref _failed) != 0) return;
            Volatile.Write(ref _lastProcess, Stopwatch.GetTimestamp());
            if (Volatile.Read(ref _wantStop) != 0)
            {
                if (Started) DoStopProcessing();
                Started = false;
                Volatile.Write(ref _wantStop, 0);
                return;
            }
            if (!Started)
            {
                if (!DoStartProcessing()) return;
                Started = true;
            }
            if (Interlocked.Exchange(ref _wantReset, 0) != 0) DoReset();
            var frames = Math.Min(left.Length, MaxFrames);
            var n = TakeChanges(out var first);
            // The plugin ABIs take pointers (an empty span fixes to null). The chain's buffers are native: nothing to pin.
            fixed (float* l = left, r = right) DoProcess(l, r, frames, first, n);
        }
        finally
        {
            NativePlugins.AudioThread = false;
            Volatile.Write(ref _owner, 0);
        }
    }

    public void RequestReset() => Volatile.Write(ref _wantReset, 1);

    /// <summary>
    /// Parameter changes queued since the last call, as a contiguous run in a scratch area (the consumer, audio or
    /// control-with-ownership, is always one at a time).
    /// </summary>
    private int TakeChanges(out ParamChange* first)
    {
        var r = _queueRead;
        var w = Volatile.Read(ref _queueWrite);
        var n = (int)Math.Min(w - r, _scratch.Length);
        for (var i = 0; i < n; i++) _scratch[i] = _queue[(r + i) % QueueSize];
        Volatile.Write(ref _queueRead, r + n);
        first = ScratchPtr;
        return n;
    }

    private readonly ParamChange[] _scratch = GC.AllocateArray<ParamChange>(256, pinned: true);
    private ParamChange* ScratchPtr => (ParamChange*)Unsafe.AsPointer(ref _scratch[0]);

    /// <summary>The plugin changed a parameter itself (its editor): audio or control thread.</summary>
    protected void PluginChangedParam(uint id, double value)
    {
        if (!IndexById.TryGetValue(id, out var index)) return;
        var values = Values;
        if ((uint)index < (uint)values.Length) Volatile.Write(ref values[index], value);
        MarkDirty();
    }

    // ---------------- format specifics ----------------

    protected abstract string? DoActivate(double sampleRate, int maxFrames);
    protected abstract void DoDeactivate();
    protected abstract bool DoStartProcessing();
    protected abstract void DoStopProcessing();
    protected abstract void DoReset();
    protected abstract void DoProcess(float* left, float* right, int frames, ParamChange* changes, int count);
    /// <summary>Applies parameter changes while not processing (CLAP params.flush).</summary>
    protected abstract void DoFlush(ParamChange* changes, int count);
    protected abstract void DoDestroy();

    /// <summary>Copies the plugin's output buffers back into the chain's.</summary>
    protected void CopyOut(float* left, float* right, int frames, int outChannels)
    {
        var bytes = frames * sizeof(float);
        Buffer.MemoryCopy(OutL, left, bytes, bytes);
        if (right != null) Buffer.MemoryCopy(outChannels >= 2 ? OutR : OutL, right, bytes, bytes);
    }

    public void Dispose()
    {
        if (_disposed) return;
        CloseGui();
        Deactivate();
        Exclusive(() => _disposed = true);
        DoDestroy();
        NativeMemory.Free(_queue);
        NativeMemory.Free(OutL);
        NativeMemory.Free(OutR);
        NativeMemory.Free(Mono);
        GC.SuppressFinalize(this);
    }
}

[StructLayout(LayoutKind.Sequential)]
public readonly record struct ParamChange(uint Id, double Value);

/// <summary>A plugin a CLAP or VST3 file offers (from a scan).</summary>
public sealed record NativePluginDescription(PluginFormat Format, string Path, string Id, string Name, string Vendor,
    string Version, string[] Features, bool IsEffect);
