using Fretbuzz.Dsp;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Game.Playback;

/// <summary>
/// A short chime as song audio, to check that the chosen output is the one that is heard: three plucked notes of a
/// chord, the first on the left, the second on the right, the third in the middle. Generated on the fly.
/// </summary>
public sealed class TestSound(int sampleRate = 48000) : IAudioReader
{
    /// <summary>How long it is.</summary>
    public const double Seconds = 1.8;
    private const double NoteEvery = 0.3;
    private static readonly double[] Notes = [329.63, 415.30, 493.88]; // E4, G♯4, B4
    private static readonly (float Left, float Right)[] Pan = [(1, 0.15f), (0.15f, 1), (0.8f, 0.8f)];

    public int Channels => 2;
    public int SampleRate => sampleRate;
    public long Frames => (long)(Seconds * sampleRate);
    public long Position { get; set; }

    public int Read(Span<float> buffer)
    {
        var frames = (int)Math.Min(buffer.Length / 2, Frames - Position);
        if (frames <= 0) return 0;
        for (var i = 0; i < frames; i++)
        {
            var t = (Position + i) / (double)sampleRate;
            float left = 0, right = 0;
            for (var k = 0; k < Notes.Length; k++)
            {
                var u = t - k * NoteEvery;
                if (u < 0) break;
                // A soft attack (no click), a decay like a plucked string, a little of the octave for colour.
                var envelope = Math.Min(1, u / 0.004) * Math.Exp(-u * 3.2);
                var x = (float)(0.3 * envelope * (Math.Sin(2 * Math.PI * Notes[k] * u) + 0.3 * Math.Sin(4 * Math.PI * Notes[k] * u)));
                left += x * Pan[k].Left;
                right += x * Pan[k].Right;
            }
            // Out to silence at the end.
            var fade = (float)Math.Clamp((Seconds - t) / 0.15, 0, 1);
            buffer[2 * i] = left * fade;
            buffer[2 * i + 1] = right * fade;
        }
        Position += frames;
        return frames;
    }

    public void Dispose() { }
}
