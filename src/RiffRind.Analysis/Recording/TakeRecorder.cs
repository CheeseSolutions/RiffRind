using RiffRind.Audio.Engine;
using RiffRind.Audio.Files;

namespace RiffRind.Analysis.Recording;

/// <summary>What to record: the dry input(s), the processed output, or both in one take.</summary>
public enum RecordMode { Both = 0, DI = 1, Processed = 2 }

/// <summary>One track of a take: its name (<c>"DI"</c>, <c>"DI 2"</c>, <c>"Processed"</c>) and which channels of the tap frame it holds.</summary>
public sealed record TakeTrack(string Name, int[] TapChannels);

/// <summary>The layout of a take: the tap to request and the tracks it is split into. Where the tracks go is the caller's.</summary>
public sealed record TakePlan(TapSpec Tap, int TapChannels, IReadOnlyList<TakeTrack> Tracks)
{
    /// <summary>Seconds of audio the tap buffers; the writer only has to keep up on average.</summary>
    public const int BufferSeconds = 8;

    /// <summary>
    /// DI: the exact engine input of every input (before gain), mono, one track each. Processed: the mixed chain
    /// output (before master volume and mute), stereo. All in one tap, so every track starts on the same frame.
    /// </summary>
    public static TakePlan Create(RecordMode mode, int inputCount, int sampleRate)
    {
        var sources = new List<int>();
        var tracks = new List<TakeTrack>();
        if (mode != RecordMode.Processed)
        {
            for (var k = 0; k < inputCount; k++)
            {
                tracks.Add(new TakeTrack(inputCount > 1 ? $"DI {k + 1}" : "DI", [sources.Count]));
                sources.Add(TapSource.Input(k));
            }
        }

        if (mode != RecordMode.DI)
        {
            tracks.Add(new TakeTrack("Processed", [sources.Count, sources.Count + 1]));
            sources.Add(TapSource.ChainOutput);
            sources.Add(TapSource.ChainOutputRight);
        }
        return new TakePlan(TapSpec.Of(Math.Max(sampleRate, 8000) * BufferSeconds, [.. sources]), sources.Count, tracks);
    }
}

/// <summary>How a take ended.</summary>
/// <param name="Files">Where the tracks went (the sinks' names), in the plan's order.</param>
public sealed record TakeResult(IReadOnlyList<string> Files, long Frames, int SampleRate, long DroppedFrames, string? Error)
{
    public double Seconds => SampleRate > 0 ? (double)Frames / SampleRate : 0;
}

/// <summary>
/// Writes a take from an engine tap on its own thread (never the audio thread). Every file gets the same frames, so
/// the tracks line up to the sample. If the writer falls behind the tap's buffer, whole frames are dropped from
/// every track alike and counted in <see cref="DroppedFrames"/>.
/// </summary>
public sealed class TakeRecorder : IDisposable
{
    private const int ChunkFrames = 4096;
    private readonly NativeFloatRing _tap;
    private readonly int _channels, _sampleRate;
    private readonly IReadOnlyList<TakeTrack> _tracks;
    private readonly IAudioSink[] _sinks;
    private readonly TapLoop _loop = new();
    private long _frames;
    private string? _error;
    private TakeResult? _result;

    /// <param name="tap">The plan's tap, read only by this recorder.</param>
    /// <param name="open">Opens a track's sink (name, channels), here on the calling thread; e.g. <c>WavWriter.InFolder</c>.</param>
    public TakeRecorder(NativeFloatRing tap, TakePlan plan, Func<string, int, IAudioSink> open, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plan.TapChannels);
        _tap = tap;
        _channels = plan.TapChannels;
        _tracks = plan.Tracks;
        _sampleRate = sampleRate;
        _sinks = new IAudioSink[_tracks.Count];
        try
        {
            for (var i = 0; i < _tracks.Count; i++) _sinks[i] = open(_tracks[i].Name, _tracks[i].TapChannels.Length);
        }
        catch
        {
            foreach (var w in _sinks) w?.Dispose();
            throw;
        }
        var track = new float[ChunkFrames * _tracks.Max(f => f.TapChannels.Length)];
        var lastFlush = Environment.TickCount64;
        _loop.Start(new TapLoop.Work
        {
            Name = "RiffRind recorder",
            Priority = ThreadPriority.AboveNormal,
            Tap = tap,
            Chunk = new float[ChunkFrames * _channels], // whole frames only: the engine writes whole frames
            IdleMs = 20,
            DrainOnStop = true,
            OnChunk = chunk =>
            {
                if (Error is not null) return; // keep draining so the tap doesn't count drops for a take that already failed
                try { Write(chunk, track); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Volatile.Write(ref _error, e.Message); }
            },
            OnIdle = () =>
            {
                if (Error is not null || Environment.TickCount64 - lastFlush <= 1000) return;
                try { foreach (var w in _sinks) w.Flush(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Volatile.Write(ref _error, e.Message); }
                lastFlush = Environment.TickCount64;
            },
        });
    }

    public long Frames => Interlocked.Read(ref _frames);
    public double Seconds => _sampleRate > 0 ? (double)Frames / _sampleRate : 0;
    /// <summary>Frames the tap dropped. After <see cref="Stop"/> the value is final and the tap is no longer read (it may be freed).</summary>
    public long DroppedFrames => Volatile.Read(ref _result)?.DroppedFrames ?? _tap.Dropped / _channels;
    public string? Error => Volatile.Read(ref _error);

    private void Write(ReadOnlySpan<float> chunk, float[] track)
    {
        var frames = chunk.Length / _channels;
        for (var f = 0; f < _tracks.Count; f++)
        {
            var map = _tracks[f].TapChannels;
            var n = map.Length;
            for (var t = 0; t < frames; t++)
                for (var c = 0; c < n; c++) track[t * n + c] = chunk[t * _channels + map[c]];
            if (_sinks[f].Write(track.AsSpan(0, frames * n)) < frames) throw new IOException("the file reached its size limit");
        }
        Interlocked.Add(ref _frames, frames);
    }

    /// <summary>
    /// Writes what the tap holds, closes the sinks and returns the result. The caller then destroys the tap; nothing
    /// here reads it afterwards.
    /// </summary>
    public TakeResult Stop()
    {
        if (_result is not null) return _result;
        _loop.Stop();
        var error = Error;
        foreach (var w in _sinks)
        {
            try { w.Dispose(); }
            catch (IOException e) { error ??= e.Message; }
        }
        var result = new TakeResult([.. _sinks.Select(w => w.Name)], Frames, _sampleRate, _tap.Dropped / _channels, error);
        Volatile.Write(ref _result, result);
        return result;
    }

    public void Dispose() => Stop();
}
