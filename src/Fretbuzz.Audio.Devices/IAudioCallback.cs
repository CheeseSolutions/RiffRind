namespace Fretbuzz.Audio.Devices;

/// <summary>
/// What a backend drives: the engine's real-time kernel. <see cref="Process"/> runs on the backend's audio thread
/// and must not allocate, lock, log or do I/O.
/// </summary>
public unsafe interface IAudioCallback
{
    /// <summary>Largest block a backend may pass to <see cref="Process"/>.</summary>
    const int MaxFrames = 8192;

    /// <summary>Called by a backend before it starts its audio thread.</summary>
    void OnStart(int inputCount);

    /// <summary>
    /// One audio cycle. A null input is an unconnected port (silence); null outputs are skipped.
    /// </summary>
    /// <param name="inputs">Pointers to <paramref name="inputCount"/> input buffers of <paramref name="frames"/> samples.</param>
    /// <param name="cycleStartNs">Start of this cycle on CLOCK_MONOTONIC (or the backend's clock), 0 if unknown.</param>
    /// <param name="periodNs">Length of the cycle; returning later than start + period counts as late.</param>
    /// <param name="position">Stream position in frames, used to detect skipped cycles; -1 if unknown.</param>
    void Process(float** inputs, int inputCount, float* outL, float* outR, int frames, int sampleRate,
        long cycleStartNs, long periodNs, long position, bool backendXrun);
}
