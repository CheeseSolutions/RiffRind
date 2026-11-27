namespace Fretbuzz.Dsp;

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
}
