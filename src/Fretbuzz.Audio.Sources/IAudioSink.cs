namespace Fretbuzz.Audio.Sources;

/// <summary>
/// Where interleaved float frames go: a file being written, for one. Not thread-safe: one writer thread. The analysis
/// writes into sinks it is given; which files they are is the app's business (ADR 0011).
/// </summary>
public interface IAudioSink : IDisposable
{
    int Channels { get; }
    /// <summary>Where the audio goes, for people (a file's path).</summary>
    string Name { get; }
    /// <summary>Appends interleaved frames; returns how many fit (fewer only when the sink is full).</summary>
    int Write(ReadOnlySpan<float> interleaved);
    /// <summary>Makes what was written so far safe (a file stays readable if the program dies).</summary>
    void Flush();
}
