using Fretbuzz.Engine;
using Fretbuzz.Formats.Wav;

namespace Fretbuzz.Analysis.Recording;

/// <summary>What to record: the dry input(s), the processed output, or both in one take.</summary>
public enum RecordMode { Both = 0, DI = 1, Processed = 2 }

/// <summary>One output file of a take: which channels of the tap frame it holds.</summary>
public sealed record TakeFile(string Path, int[] TapChannels);

/// <summary>The layout of a take: the tap to request and the files it is split into.</summary>
public sealed record TakePlan(TapSpec Tap, int TapChannels, IReadOnlyList<TakeFile> Files)
{
    /// <summary>Seconds of audio the tap buffers; the writer only has to keep up on average.</summary>
    public const int BufferSeconds = 8;

    /// <summary>
    /// DI: the exact engine input of every input (before gain), mono, one file each. Processed: the mixed chain
    /// output (before master volume and mute), stereo. All in one tap, so every file starts on the same frame.
    /// </summary>
    public static TakePlan Create(string folder, RecordMode mode, int inputCount, int sampleRate, DateTime now)
    {
        var stamp = now.ToString("yyyy-MM-dd HH-mm-ss");
        var sources = new List<int>();
        var files = new List<TakeFile>();
        if (mode != RecordMode.Processed)
            for (var k = 0; k < inputCount; k++)
            {
                files.Add(new TakeFile(System.IO.Path.Combine(folder, $"{stamp} DI{(inputCount > 1 ? $" {k + 1}" : "")}.wav"), [sources.Count]));
                sources.Add(TapSource.Input(k));
            }
        if (mode != RecordMode.DI)
        {
            files.Add(new TakeFile(System.IO.Path.Combine(folder, $"{stamp} Processed.wav"), [sources.Count, sources.Count + 1]));
            sources.Add(TapSource.ChainOutput);
            sources.Add(TapSource.ChainOutputRight);
        }
        return new TakePlan(TapSpec.Of(Math.Max(sampleRate, 8000) * BufferSeconds, [.. sources]), sources.Count, files);
    }
}

/// <summary>How a take ended.</summary>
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
    private readonly IReadOnlyList<TakeFile> _files;
    private readonly WavWriter[] _writers;
    private readonly Thread _thread;
    private volatile bool _stop;
    private long _frames;
    private string? _error;
    private TakeResult? _result;

    /// <param name="tap">A tap with <paramref name="tapChannels"/> interleaved channels, read only by this recorder.</param>
    public TakeRecorder(NativeFloatRing tap, int tapChannels, IReadOnlyList<TakeFile> files, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tapChannels);
        _tap = tap;
        _channels = tapChannels;
        _files = files;
        _sampleRate = sampleRate;
        _writers = new WavWriter[files.Count];
        try
        {
            for (var i = 0; i < files.Count; i++)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(files[i].Path)!);
                _writers[i] = new WavWriter(files[i].Path, files[i].TapChannels.Length, sampleRate);
            }
        }
        catch
        {
            foreach (var w in _writers) w?.Dispose();
            throw;
        }
        _thread = new Thread(Run) { IsBackground = true, Name = "Fretbuzz recorder", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public long Frames => Interlocked.Read(ref _frames);
    public double Seconds => _sampleRate > 0 ? (double)Frames / _sampleRate : 0;
    /// <summary>Frames the tap dropped. After <see cref="Stop"/> the value is final and the tap is no longer read (it may be freed).</summary>
    public long DroppedFrames => Volatile.Read(ref _result)?.DroppedFrames ?? _tap.Dropped / _channels;
    public string? Error => Volatile.Read(ref _error);

    private void Run()
    {
        var chunk = new float[ChunkFrames * _channels];
        var track = new float[ChunkFrames * _files.Max(f => f.TapChannels.Length)];
        var lastFlush = Environment.TickCount64;
        try
        {
            while (true)
            {
                var stopping = _stop;
                int samples;
                // Whole frames only: the engine writes whole frames, so the count is always a multiple.
                while ((samples = _tap.Read(chunk)) > 0)
                {
                    var frames = samples / _channels;
                    for (var f = 0; f < _files.Count; f++)
                    {
                        var map = _files[f].TapChannels;
                        var n = map.Length;
                        for (var t = 0; t < frames; t++)
                            for (var c = 0; c < n; c++) track[t * n + c] = chunk[t * _channels + map[c]];
                        if (_writers[f].Write(track.AsSpan(0, frames * n)) < frames) throw new IOException("the file reached the WAV size limit (4 GiB)");
                    }
                    Interlocked.Add(ref _frames, frames);
                }
                if (stopping) break;
                if (Environment.TickCount64 - lastFlush > 1000)
                {
                    foreach (var w in _writers) w.Flush();
                    lastFlush = Environment.TickCount64;
                }
                Thread.Sleep(20);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Volatile.Write(ref _error, e.Message);
            // Keep draining so the tap doesn't count drops for a take that already failed.
            while (!_stop) { _tap.Read(chunk); Thread.Sleep(20); }
        }
    }

    /// <summary>
    /// Writes what the tap holds, closes the files and returns the result. The caller then destroys the tap; nothing
    /// here reads it afterwards.
    /// </summary>
    public TakeResult Stop()
    {
        if (_result is not null) return _result;
        _stop = true;
        _thread.Join();
        string? error = Error;
        foreach (var w in _writers)
        {
            try { w.Dispose(); }
            catch (IOException e) { error ??= e.Message; }
        }
        var result = new TakeResult([.. _files.Select(f => f.Path)], Frames, _sampleRate, _tap.Dropped / _channels, error);
        Volatile.Write(ref _result, result);
        return result;
    }

    public void Dispose() => Stop();
}
