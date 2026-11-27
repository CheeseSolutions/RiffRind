namespace Fretbuzz.Audio.Sources;

/// <summary>
/// Audio read forward in interleaved float frames: a decoder, or a stage that transforms another source (resampling,
/// time stretching). Not thread-safe; one consumer.
/// </summary>
public interface IAudioSource
{
    int Channels { get; }
    int SampleRate { get; }
    /// <summary>Reads up to <c>buffer.Length / Channels</c> frames; returns frames read (0 at the end).</summary>
    int Read(Span<float> buffer);
}

/// <summary>Decoded audio that knows its length and seeks. A stage on top of it is rebuilt after a seek.</summary>
public interface IAudioReader : IAudioSource, IDisposable
{
    /// <summary>Total frames (0 when unknown).</summary>
    long Frames { get; }
    long Position { get; set; }
}

public static class AudioReaderExtensions
{
    /// <summary>Decodes everything that's left, interleaved (tests, short files).</summary>
    public static float[] ReadAll(this IAudioReader reader)
    {
        var result = new List<float>();
        var buffer = new float[4096 * reader.Channels];
        int n;
        while ((n = reader.Read(buffer)) > 0) result.AddRange(buffer.AsSpan(0, n * reader.Channels));
        return [.. result];
    }

    /// <summary>
    /// Decodes everything that's left into one channel (the average of the channels), for analysis and drawing.
    /// <paramref name="progress"/>: 0–1 when the length is known.
    /// </summary>
    public static (float[] Samples, int SampleRate) ReadMono(this IAudioReader reader, Action<float>? progress = null, CancellationToken cancel = default)
    {
        var channels = reader.Channels;
        var result = new List<float>(reader.Frames > 0 ? (int)Math.Min(reader.Frames, int.MaxValue / 2) : 1 << 20);
        var buffer = new float[8192 * channels];
        int n;
        while ((n = reader.Read(buffer)) > 0)
        {
            cancel.ThrowIfCancellationRequested();
            for (var i = 0; i < n; i++)
            {
                var sum = 0f;
                for (var c = 0; c < channels; c++) sum += buffer[i * channels + c];
                result.Add(sum / channels);
            }
            if (reader.Frames > 0) progress?.Invoke(Math.Min(1f, (float)result.Count / reader.Frames));
        }
        return ([.. result], reader.SampleRate);
    }
}
